namespace PaymentService.Payments;

public enum PaymentStatus
{
    Pending,
    Completed,
    Failed
}

public sealed record Payment(
    Guid Id,
    Guid OrderId,
    decimal Amount,
    string Currency,
    PaymentStatus Status,
    DateTimeOffset CreatedAtUtc);