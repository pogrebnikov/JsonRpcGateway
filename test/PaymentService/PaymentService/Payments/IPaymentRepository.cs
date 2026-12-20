namespace PaymentService.Payments;

public interface IPaymentRepository
{
    Payment Add(Payment payment);
    IReadOnlyList<Payment> List();
    int Clear();
}