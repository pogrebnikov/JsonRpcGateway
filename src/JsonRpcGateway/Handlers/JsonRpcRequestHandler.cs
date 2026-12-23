using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using JsonRpcGateway.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace JsonRpcGateway.Handlers;

public static class JsonRpcRequestHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    // Headers that describe the incoming connection or body and must not be
    // copied verbatim to a different request. Content-Type is handled separately.
    private static readonly HashSet<string> ExcludedRequestHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        HeaderNames.Host,
        HeaderNames.Connection,
        HeaderNames.ContentLength,
        HeaderNames.ContentType,
        HeaderNames.ContentEncoding,
        HeaderNames.ContentRange,
        HeaderNames.ContentMD5,
        HeaderNames.Expect,
        HeaderNames.KeepAlive,
        "Proxy-Connection",
        HeaderNames.ProxyAuthenticate,
        HeaderNames.ProxyAuthorization,
        "TE",
        HeaderNames.Trailer,
        HeaderNames.TransferEncoding,
        HeaderNames.Upgrade
    };

    public static async Task HandleAsync(
        HttpContext context,
        IHttpClientFactory httpClientFactory,
        IOptions<GatewayConfiguration> gatewayOptions,
        CancellationToken cancellationToken)
    {
        if (!context.Request.HasJsonContentType())
        {
            context.Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
            return;
        }

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            await WriteJsonAsync(context, CreateError(null, -32700, "Parse error"), cancellationToken);
            return;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Array)
            {
                await HandleBatchAsync(context, root, httpClientFactory, gatewayOptions.Value, cancellationToken);
                return;
            }

            var response = await ProcessRequestAsync(
                root, context.Request.Headers, httpClientFactory, gatewayOptions.Value, cancellationToken);
            if (response is null)
            {
                context.Response.StatusCode = StatusCodes.Status204NoContent;
                return;
            }

            await WriteJsonAsync(context, response, cancellationToken);
        }
    }

    private static async Task HandleBatchAsync(
        HttpContext context,
        JsonElement batch,
        IHttpClientFactory httpClientFactory,
        GatewayConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (batch.GetArrayLength() == 0)
        {
            await WriteJsonAsync(context, CreateError(null, -32600, "Invalid Request"), cancellationToken);
            return;
        }

        var tasks = batch.EnumerateArray()
            .Select(item => ProcessRequestAsync(
                item, context.Request.Headers, httpClientFactory, configuration, cancellationToken));
        var responses = (await Task.WhenAll(tasks)).Where(response => response is not null).ToArray();

        if (responses.Length == 0)
        {
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }

        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync("[" + string.Join(',', responses) + "]", cancellationToken);
    }

    private static async Task<string?> ProcessRequestAsync(
        JsonElement request,
        IHeaderDictionary requestHeaders,
        IHttpClientFactory httpClientFactory,
        GatewayConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (request.ValueKind != JsonValueKind.Object)
            return CreateError(null, -32600, "Invalid Request");

        var hasId = request.TryGetProperty("id", out var idElement);
        var id = hasId ? idElement.GetRawText() : null;

        if ((hasId && idElement.ValueKind is not (JsonValueKind.String or JsonValueKind.Number
                or JsonValueKind.Null)) ||
            !request.TryGetProperty("jsonrpc", out var version) ||
            version.ValueKind != JsonValueKind.String || version.GetString() != "2.0" ||
            !request.TryGetProperty("method", out var methodElement) ||
            methodElement.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(methodElement.GetString()) ||
            (request.TryGetProperty("params", out var parameters) &&
             parameters.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array)))
            return CreateError(hasId ? id : null, -32600, "Invalid Request");

        var method = methodElement.GetString()!;
        var destination = configuration.Destinations
            .FirstOrDefault(item => item.Methods.Contains(method, StringComparer.Ordinal));

        if (destination is null)
            return hasId ? CreateError(id, -32601, "Method not found") : null;

        try
        {
            using var client = httpClientFactory.CreateClient(nameof(JsonRpcRequestHandler));
            var content = new StringContent(request.GetRawText(), Encoding.UTF8, "application/json");
            using var message = new HttpRequestMessage(HttpMethod.Post, destination.Url)
            {
                Content = content
            };
            CopyRequestHeaders(requestHeaders, message);
            using var response =
                await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

            // JSON-RPC notifications must not produce a response, even if the destination does.
            if (!hasId)
                return null;

            if (string.IsNullOrWhiteSpace(responseBody))
                return CreateError(id, -32603, "Empty response from destination");

            return responseBody;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return hasId ? CreateError(id, -32603, "Internal error") : null;
        }
    }

    private static void CopyRequestHeaders(IHeaderDictionary requestHeaders, HttpRequestMessage destinationRequest)
    {
        var content = destinationRequest.Content!;
        var headersToSkip = new HashSet<string>(ExcludedRequestHeaders, StringComparer.OrdinalIgnoreCase);

        // RFC 9110: headers nominated by the Connection header are hop-by-hop
        // as well and must not be forwarded.
        foreach (var connectionValue in requestHeaders.Connection)
        {
            if (connectionValue is null)
                continue;

            foreach (var token in connectionValue.Split(','))
            {
                var name = token.Trim();
                if (name.Length > 0)
                    headersToSkip.Add(name);
            }
        }

        foreach (var header in requestHeaders)
        {
            if (headersToSkip.Contains(header.Key) || header.Value.Count == 0)
                continue;

            var values = header.Value.ToArray();
            if (!destinationRequest.Headers.TryAddWithoutValidation(header.Key, values))
                content.Headers.TryAddWithoutValidation(header.Key, values);
        }

        // Preserve the media type supplied by the caller (the gateway already
        // validated that it is a JSON media type).
        if (requestHeaders.TryGetValue(HeaderNames.ContentType, out var contentType) &&
            contentType.Count > 0)
        {
            content.Headers.Remove(HeaderNames.ContentType);
            content.Headers.TryAddWithoutValidation(HeaderNames.ContentType, contentType.ToArray());
        }
    }

    private static string CreateError(string? idJson, int code, string message)
    {
        var id = idJson is null ? "null" : idJson;
        var error = JsonSerializer.Serialize(new { jsonrpc = "2.0", error = new { code, message } }, JsonOptions);
        // Insert the original id token to preserve its JSON type (string/number/null).
        return error[..^1] + ",\"id\":" + id + "}";
    }

    private static async Task WriteJsonAsync(HttpContext context, string json, CancellationToken cancellationToken)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(json, cancellationToken);
    }
}
