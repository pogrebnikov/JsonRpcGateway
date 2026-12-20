using System.Text.Json;
using PaymentService.Payments;

namespace PaymentService.JsonRpc;

public sealed class JsonRpcDispatcher(PaymentMethods methods)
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
                cancellationToken.ThrowIfCancellationRequested();
                var response = DispatchOne(request);
                if (response is not null)
                    responses.Add(response);
            }

            return responses.Count == 0 ? null : responses;
        }

        return DispatchOne(input);
    }

    private JsonRpcResponse? DispatchOne(JsonElement request)
    {
        if (request.ValueKind != JsonValueKind.Object ||
            !request.TryGetProperty("jsonrpc", out var version) ||
            version.ValueKind != JsonValueKind.String ||
            version.GetString() != "2.0" ||
            !request.TryGetProperty("method", out var methodElement) ||
            methodElement.ValueKind != JsonValueKind.String)
            return JsonRpcResponse.Fail(null, JsonRpcError.InvalidRequest);

        var hasId = request.TryGetProperty("id", out var idElement);
        if (hasId && idElement.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.Null))
            return JsonRpcResponse.Fail(null, JsonRpcError.InvalidRequest);

        var id = hasId ? ReadId(idElement) : null;
        if (!hasId)
        {
            try
            {
                _ = Execute(methodElement.GetString()!, request);
            }
            catch
            {
                /* Notifications never receive a response. */
            }

            return null;
        }

        try
        {
            return JsonRpcResponse.Success(id, Execute(methodElement.GetString()!, request));
        }
        catch (KeyNotFoundException)
        {
            return JsonRpcResponse.Fail(id, JsonRpcError.MethodNotFound);
        }
        catch (Exception ex) when (ex is ArgumentException or JsonException or InvalidOperationException
                                       or FormatException or OverflowException)
        {
            return JsonRpcResponse.Fail(id,
                new JsonRpcError(JsonRpcError.InvalidParams.Code, JsonRpcError.InvalidParams.Message, ex.Message));
        }
        catch
        {
            return JsonRpcResponse.Fail(id, JsonRpcError.InternalError);
        }
    }

    private object? Execute(string method, JsonElement request)
    {
        return method switch
        {
            "Payment.Create" => methods.Create(ReadParams<CreatePaymentParams>(request)),
            "Payment.List" => methods.List(),
            "Payment.Clear" => methods.Clear(),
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