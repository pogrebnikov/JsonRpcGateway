namespace OrderService.Orders;

public sealed record OrderItem(string ProductName, int Quantity, decimal UnitPrice);

public sealed record Order(
    Guid Id,
    string CustomerName,
    IReadOnlyList<OrderItem> Items,
    DateTimeOffset CreatedAtUtc);