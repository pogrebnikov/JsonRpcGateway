using System.Globalization;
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

        var items = batch.EnumerateArray().ToArray();
        var responses = new string?[items.Length];
        var groups = new Dictionary<string, DestinationGroup>(StringComparer.Ordinal);

        for (var index = 0; index < items.Length; index++)
        {
            var item = items[index];
            if (!TryValidateRequest(item, out var hasId, out var idJson, out var idElement, out var method))
            {
                // Validation errors respond with the original id when one was supplied.
                responses[index] = CreateError(hasId ? idJson : null, -32600, "Invalid Request");
                continue;
            }

            var destination = configuration.Destinations
                .FirstOrDefault(entry => entry.Methods.Contains(method, StringComparer.Ordinal));

            if (destination is null)
            {
                if (hasId)
                    responses[index] = CreateError(idJson, -32601, "Method not found");

                continue;
            }

            if (!groups.TryGetValue(destination.Url, out var group))
            {
                group = new DestinationGroup(destination);
                groups.Add(destination.Url, group);
            }

            group.Requests.Add(new BatchRequest(
                index,
                item.GetRawText(),
                hasId,
                hasId ? idJson : null,
                hasId ? GetIdKey(idElement) : null));
        }

        var groupTasks = groups.Values
            .Select(group => SendGroupAsync(
                group, responses, context.Request.Headers, httpClientFactory, cancellationToken));
        await Task.WhenAll(groupTasks);

        var result = responses.Where(response => response is not null).ToArray();

        if (result.Length == 0)
        {
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }

        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync("[" + string.Join(',', result) + "]", cancellationToken);
    }

    private static async Task SendGroupAsync(
        DestinationGroup group,
        string?[] responses,
        IHeaderDictionary requestHeaders,
        IHttpClientFactory httpClientFactory,
        CancellationToken cancellationToken)
    {
        var requests = group.Requests;
        var payload = requests.Count == 1
            ? requests[0].RequestJson
            : "[" + string.Join(',', requests.Select(request => request.RequestJson)) + "]";

        string responseBody;
        try
        {
            using var client = httpClientFactory.CreateClient(nameof(JsonRpcRequestHandler));
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var message = new HttpRequestMessage(HttpMethod.Post, group.Destination.Url)
            {
                Content = content
            };
            CopyRequestHeaders(requestHeaders, message);
            using var response =
                await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            AssignInternalError(requests, responses);
            return;
        }

        if (requests.Count == 1)
        {
            var request = requests[0];
            if (!request.HasId)
                return;

            responses[request.Index] = string.IsNullOrWhiteSpace(responseBody)
                ? CreateError(request.IdJson, -32603, "Empty response from destination")
                : responseBody;
            return;
        }

        if (string.IsNullOrWhiteSpace(responseBody))
        {
            foreach (var request in requests)
            {
                if (request.HasId)
                    responses[request.Index] = CreateError(request.IdJson, -32603, "Empty response from destination");
            }

            return;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(responseBody);
        }
        catch (JsonException)
        {
            AssignInternalError(requests, responses);
            return;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                AssignInternalError(requests, responses);
                return;
            }

            // A downstream batch may omit notifications from its response, so
            // correlate the remaining responses back to requests by id.
            var downstreamResponses = new Dictionary<string, Queue<string>>(StringComparer.Ordinal);
            foreach (var response in document.RootElement.EnumerateArray())
            {
                if (response.ValueKind != JsonValueKind.Object ||
                    !response.TryGetProperty("id", out var idElement))
                    continue;

                var key = GetIdKey(idElement);
                if (!downstreamResponses.TryGetValue(key, out var queue))
                {
                    queue = new Queue<string>();
                    downstreamResponses.Add(key, queue);
                }

                queue.Enqueue(response.GetRawText());
            }

            foreach (var request in requests)
            {
                if (!request.HasId)
                    continue;

                if (request.IdKey is not null &&
                    downstreamResponses.TryGetValue(request.IdKey, out var queue) &&
                    queue.Count > 0)
                {
                    responses[request.Index] = queue.Dequeue();
                }
                else
                {
                    responses[request.Index] = CreateError(request.IdJson, -32603, "Internal error");
                }
            }
        }
    }

    private static void AssignInternalError(IReadOnlyList<BatchRequest> requests, string?[] responses)
    {
        foreach (var request in requests)
        {
            if (request.HasId)
                responses[request.Index] = CreateError(request.IdJson, -32603, "Internal error");
        }
    }

    private static bool TryValidateRequest(
        JsonElement request,
        out bool hasId,
        out string? idJson,
        out JsonElement idElement,
        out string method)
    {
        hasId = false;
        idJson = null;
        idElement = default;
        method = string.Empty;

        if (request.ValueKind != JsonValueKind.Object)
            return false;

        hasId = request.TryGetProperty("id", out idElement);
        if (hasId)
            idJson = idElement.GetRawText();

        if ((hasId && idElement.ValueKind is not (JsonValueKind.String or JsonValueKind.Number
                or JsonValueKind.Null)) ||
            !request.TryGetProperty("jsonrpc", out var version) ||
            version.ValueKind != JsonValueKind.String || version.GetString() != "2.0" ||
            !request.TryGetProperty("method", out var methodElement) ||
            methodElement.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(methodElement.GetString()) ||
            (request.TryGetProperty("params", out var parameters) &&
             parameters.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array)))
            return false;

        method = methodElement.GetString()!;
        return true;
    }

    private static string GetIdKey(JsonElement id)
    {
        return id.ValueKind switch
        {
            JsonValueKind.String => "s:" + id.GetString(),
            JsonValueKind.Number => "n:" + NormalizeNumber(id),
            JsonValueKind.Null => "null",
            _ => "r:" + id.GetRawText()
        };
    }

    private static string NormalizeNumber(JsonElement id)
    {
        return id.TryGetDecimal(out var number)
            ? number.ToString("G29", CultureInfo.InvariantCulture)
            : id.GetRawText();
    }

    private sealed record BatchRequest(
        int Index,
        string RequestJson,
        bool HasId,
        string? IdJson,
        string? IdKey);

    private sealed record DestinationGroup(DestinationConfiguration Destination)
    {
        public List<BatchRequest> Requests { get; } = [];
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
