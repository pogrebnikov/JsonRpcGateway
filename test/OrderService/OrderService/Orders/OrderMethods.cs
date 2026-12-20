namespace OrderService.Orders;

public sealed class OrderMethods(IOrderRepository repository)
{
    public Order Create(CreateOrderParams? parameters)
    {
        if (parameters is null)
            throw new ArgumentException("Parameters are required.");

        var customerName = parameters.CustomerName?.Trim();
        if (string.IsNullOrWhiteSpace(customerName))
            throw new ArgumentException("'customerName' is required.");

        if (parameters.Items is null || parameters.Items.Count == 0)
            throw new ArgumentException("At least one item is required.");

        foreach (var item in parameters.Items)
        {
            if (string.IsNullOrWhiteSpace(item.ProductName))
                throw new ArgumentException("Each item must have a productName.");
            if (item.Quantity <= 0)
                throw new ArgumentException("Item quantity must be greater than zero.");
            if (item.UnitPrice < 0)
                throw new ArgumentException("Item unitPrice cannot be negative.");
        }

        return repository.Add(new Order(
            Guid.NewGuid(),
            customerName,
            parameters.Items.Select(x => new OrderItem(x.ProductName.Trim(), x.Quantity, x.UnitPrice)).ToArray(),
            DateTimeOffset.UtcNow));
    }

    public IReadOnlyList<Order> List()
    {
        return repository.List();
    }

    public int Clear()
    {
        return repository.Clear();
    }
}

public sealed class CreateOrderParams
{
    public string? CustomerName { get; init; }
    public List<CreateOrderItemParams>? Items { get; init; }
}

public sealed class CreateOrderItemParams
{
    public string ProductName { get; init; } = "";
    public int Quantity { get; init; }
    public decimal UnitPrice { get; init; }
}