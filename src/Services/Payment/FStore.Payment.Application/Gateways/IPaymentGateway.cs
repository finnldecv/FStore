namespace FStore.Payment.Application.Gateways;

public record PaymentResult(bool IsSuccessful, string? FailureReason);

/// <summary>Charges a customer. The mock below is replaced by a real provider without touching the saga.</summary>
public interface IPaymentGateway
{
  Task<PaymentResult> ChargeAsync(Guid orderId, Guid userId, decimal amount, CancellationToken ct = default);
}
