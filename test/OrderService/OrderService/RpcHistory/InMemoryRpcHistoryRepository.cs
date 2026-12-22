namespace OrderService.RpcHistory;

public sealed class InMemoryRpcHistoryRepository : IRpcHistoryRepository
{
    private readonly List<string> _items = [];
    private readonly Lock _lock = new();

    public void Add(IReadOnlyList<string> methods)
    {
        ArgumentNullException.ThrowIfNull(methods);

        var s = string.Join(',', methods);

        lock (_lock)
        {
            _items.Add(s);
        }
    }

    public IReadOnlyList<string> Get()
    {
        lock (_lock)
        {
            return _items.ToArray();
        }
    }

    public int Clear()
    {
        lock (_lock)
        {
            var removedCount = _items.Count;
            _items.Clear();
            return removedCount;
        }
    }
}