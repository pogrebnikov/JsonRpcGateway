namespace OrderService.RpcHistory;

public sealed class RpcHistoryMethods(IRpcHistoryRepository repository)
{
    public IReadOnlyList<string> Get()
    {
        return repository.Get();
    }

    public int Clear()
    {
        return repository.Clear();
    }
}