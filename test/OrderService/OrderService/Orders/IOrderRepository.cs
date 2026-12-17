namespace OrderService.Orders;

public interface IOrderRepository
{
    Order Add(Order order);
    IReadOnlyList<Order> List();
}