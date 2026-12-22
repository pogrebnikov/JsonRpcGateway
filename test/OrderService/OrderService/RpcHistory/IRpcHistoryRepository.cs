namespace OrderService.RpcHistory;

public interface IRpcHistoryRepository
{
    void Add(IReadOnlyList<string> methods);

    IReadOnlyList<string> Get();

    int Clear();
}