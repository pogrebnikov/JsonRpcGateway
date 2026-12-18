using System.Text.Json.Serialization;

namespace PaymentService.JsonRpc;

public sealed record JsonRpcResponse(
    [property: JsonPropertyName("jsonrpc")]
    string Jsonrpc,
    [property: JsonPropertyName("result")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    object? Result,
    [property: JsonPropertyName("error")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    JsonRpcError? Error,
    [property: JsonPropertyName("id")] object? Id)
{
    public static JsonRpcResponse Success(object? id, object? result)
    {
        return new JsonRpcResponse("2.0", result, null, id);
    }

    public static JsonRpcResponse Fail(object? id, JsonRpcError error)
    {
        return new JsonRpcResponse("2.0", null, error, id);
    }
}