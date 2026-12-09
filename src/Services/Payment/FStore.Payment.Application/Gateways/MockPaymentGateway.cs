namespace FStore.Payment.Application.Gateways;

public class MockPaymentGateway : IPaymentGateway
{
  /// <summary>Amounts above this are declined.</summary>
  public const decimal DeclineAbove = 10000m;

  public Task<PaymentResult> ChargeAsync(Guid orderId, Guid userId, decimal amount, CancellationToken ct = default)
  {
    var result = amount <= DeclineAbove
      ? new PaymentResult(true, null)
      : new PaymentResult(false, "Credit card declined (Amount exceeds limit).");
    return Task.FromResult(result);
  }
}
