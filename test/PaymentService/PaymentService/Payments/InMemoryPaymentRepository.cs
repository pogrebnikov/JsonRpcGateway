using System.Collections.Concurrent;

namespace PaymentService.Payments;

public sealed class InMemoryPaymentRepository : IPaymentRepository
{
    private readonly ConcurrentDictionary<Guid, Payment> _payments = new();

    public Payment Add(Payment payment)
    {
        if (!_payments.TryAdd(payment.Id, payment))
            throw new InvalidOperationException("A payment with this ID already exists.");

        return payment;
    }

    public IReadOnlyList<Payment> List()
    {
        return [.. _payments.Values.OrderByDescending(x => x.CreatedAtUtc)];
    }

    public int Clear()
    {
        var removedCount = _payments.Count;
        _payments.Clear();
        return removedCount;
    }
}