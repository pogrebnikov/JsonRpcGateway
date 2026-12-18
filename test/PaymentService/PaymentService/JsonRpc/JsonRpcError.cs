namespace PaymentService.JsonRpc;

public sealed record JsonRpcError(int Code, string Message, object? Data = null)
{
    public static readonly JsonRpcError ParseError = new(-32700, "Parse error");
    public static readonly JsonRpcError InvalidRequest = new(-32600, "Invalid Request");
    public static readonly JsonRpcError MethodNotFound = new(-32601, "Method not found");
    public static readonly JsonRpcError InvalidParams = new(-32602, "Invalid params");
    public static readonly JsonRpcError InternalError = new(-32603, "Internal error");
}