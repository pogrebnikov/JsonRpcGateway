using System.Text.Json;

namespace OrderService.RpcHistory;

public sealed class RpcHistoryMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IRpcHistoryRepository repository)
    {
        if (!HttpMethods.IsPost(context.Request.Method) ||
            !context.Request.Headers.ContainsKey("history"))
        {
            await next(context);
            return;
        }

        var methods = await ReadMethodsAsync(context.Request, context.RequestAborted);
        repository.Add(methods);

        await next(context);
    }

    private static async Task<IReadOnlyList<string>> ReadMethodsAsync(
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        request.EnableBuffering();

        try
        {
            using var document = await JsonDocument.ParseAsync(
                request.Body,
                cancellationToken: cancellationToken);

            var methods = new List<string>();
            CollectMethods(document.RootElement, methods);
            return methods;
        }
        catch (JsonException)
        {
            // Keep tracking the POST even when its body is not valid JSON.
            return Array.Empty<string>();
        }
        finally
        {
            if (request.Body.CanSeek)
                request.Body.Position = 0;
        }
    }

    private static void CollectMethods(JsonElement element, ICollection<string> methods)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
                CollectMethods(item, methods);

            return;
        }

        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty("method", out var methodElement) &&
            methodElement.ValueKind == JsonValueKind.String)
        {
            var method = methodElement.GetString();
            if (!string.IsNullOrWhiteSpace(method))
                methods.Add(method);
        }
    }
}