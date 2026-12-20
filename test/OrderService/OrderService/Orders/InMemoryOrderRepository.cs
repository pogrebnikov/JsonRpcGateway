using System.Collections.Concurrent;

namespace OrderService.Orders;

public sealed class InMemoryOrderRepository : IOrderRepository
{
    private readonly ConcurrentDictionary<Guid, Order> _orders = new();

    public Order Add(Order order)
    {
        if (!_orders.TryAdd(order.Id, order))
            throw new InvalidOperationException("An order with this ID already exists.");

        return order;
    }

    public IReadOnlyList<Order> List()
    {
        return _orders.Values.OrderByDescending(x => x.CreatedAtUtc).ToArray();
    }

    public int Clear()
    {
        var removedCount = _orders.Count;
        _orders.Clear();
        return removedCount;
    }
}