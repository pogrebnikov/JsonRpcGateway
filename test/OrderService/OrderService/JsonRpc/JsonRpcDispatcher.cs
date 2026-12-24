using System.Text.Json;
using OrderService.Orders;
using OrderService.RpcHistory;

namespace OrderService.JsonRpc;

public sealed class JsonRpcDispatcher(OrderMethods methods, RpcHistoryMethods historyMethods)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public async Task<object?> DispatchAsync(JsonElement input, CancellationToken cancellationToken = default)
    {
        if (input.ValueKind == JsonValueKind.Array)
        {
            if (input.GetArrayLength() == 0)
                return JsonRpcResponse.Fail(null, JsonRpcError.InvalidRequest);

            var responses = new List<JsonRpcResponse>();
            foreach (var request in input.EnumerateArray())
            {
                var response = await DispatchOneAsync(request, cancellationToken);
                if (response is not null) responses.Add(response);
            }

            return responses.Count == 0 ? null : responses;
        }

        return await DispatchOneAsync(input, cancellationToken);
    }

    private Task<JsonRpcResponse?> DispatchOneAsync(JsonElement request, CancellationToken cancellationToken)
    {
        if (request.ValueKind != JsonValueKind.Object ||
            !request.TryGetProperty("jsonrpc", out var version) ||
            version.ValueKind != JsonValueKind.String ||
            version.GetString() != "2.0" ||
            !request.TryGetProperty("method", out var methodElement) ||
            methodElement.ValueKind != JsonValueKind.String)
            return Task.FromResult<JsonRpcResponse?>(JsonRpcResponse.Fail(null, JsonRpcError.InvalidRequest));

        var hasId = request.TryGetProperty("id", out var idElement);
        if (hasId && idElement.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.Null))
            return Task.FromResult<JsonRpcResponse?>(JsonRpcResponse.Fail(null, JsonRpcError.InvalidRequest));

        var id = hasId ? ReadId(idElement) : null;

        // Notifications (requests without an id) must not receive a response.
        if (!hasId)
        {
            _ = Execute(methodElement.GetString()!, request, cancellationToken);
            return Task.FromResult<JsonRpcResponse?>(null);
        }

        try
        {
            var result = Execute(methodElement.GetString()!, request, cancellationToken);
            return Task.FromResult<JsonRpcResponse?>(JsonRpcResponse.Success(id, result));
        }
        catch (KeyNotFoundException)
        {
            return Task.FromResult<JsonRpcResponse?>(JsonRpcResponse.Fail(id, JsonRpcError.MethodNotFound));
        }
        catch (Exception ex) when (ex is ArgumentException or JsonException or InvalidOperationException)
        {
            return Task.FromResult<JsonRpcResponse?>(JsonRpcResponse.Fail(id,
                new JsonRpcError(JsonRpcError.InvalidParams.Code, JsonRpcError.InvalidParams.Message, ex.Message)));
        }
        catch
        {
            return Task.FromResult<JsonRpcResponse?>(JsonRpcResponse.Fail(id, JsonRpcError.InternalError));
        }
    }

    private object? Execute(string method, JsonElement request, CancellationToken cancellationToken)
    {
        return method switch
        {
            "Order.Create" => methods.Create(ReadParams<CreateOrderParams>(request)),
            "Order.List" => methods.List(),
            "Order.Clear" => methods.Clear(),
            "RpcHistory.Get" => historyMethods.Get(),
            "RpcHistory.Clear" => historyMethods.Clear(),
            _ => throw new KeyNotFoundException()
        };
    }

    private static T? ReadParams<T>(JsonElement request)
    {
        if (!request.TryGetProperty("params", out var parameters))
            throw new ArgumentException("The params property is required.");

        if (parameters.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
            throw new ArgumentException("The params property must be an object or array.");

        return parameters.Deserialize<T>(JsonOptions);
    }

    private static object? ReadId(JsonElement id)
    {
        return id.ValueKind switch
        {
            JsonValueKind.String => id.GetString(),
            JsonValueKind.Number when id.TryGetInt64(out var number) => number,
            JsonValueKind.Null => null,
            _ => null
        };
    }
}