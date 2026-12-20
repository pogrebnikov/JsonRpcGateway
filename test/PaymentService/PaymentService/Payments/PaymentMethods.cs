namespace PaymentService.Payments;

public sealed class PaymentMethods(IPaymentRepository repository)
{
    public Payment Create(CreatePaymentParams? parameters)
    {
        if (parameters is null)
            throw new ArgumentException("Parameters are required.");

        if (parameters.OrderId == Guid.Empty)
            throw new ArgumentException("'orderId' must be a valid non-empty GUID.");

        if (parameters.Amount <= 0)
            throw new ArgumentException("'amount' must be greater than zero.");

        var currency = parameters.Currency?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(currency) || currency.Length != 3 || !currency.All(char.IsAsciiLetter))
            throw new ArgumentException("'currency' must be a three-letter ISO-style currency code.");

        return repository.Add(new Payment(
            Guid.NewGuid(),
            parameters.OrderId,
            decimal.Round(parameters.Amount, 2, MidpointRounding.ToEven),
            currency,
            PaymentStatus.Pending,
            DateTimeOffset.UtcNow));
    }

    public IReadOnlyList<Payment> List()
    {
        return repository.List();
    }

    public int Clear()
    {
        return repository.Clear();
    }
}

public sealed class CreatePaymentParams
{
    public Guid OrderId { get; init; }
    public decimal Amount { get; init; }
    public string? Currency { get; init; }
}