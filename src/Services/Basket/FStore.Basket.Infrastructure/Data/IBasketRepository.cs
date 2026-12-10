using FStore.Basket.Domain.Entities;

namespace FStore.Basket.Infrastructure.Data;

public interface IBasketRepository
{
  Task<ShoppingCart?> GetBasketAsync(Guid userId);
  Task SaveBasketAsync(ShoppingCart cart);
  Task DeleteBasketAsync(Guid userId);
  Task<IEnumerable<Guid>> GetUserIdsByProductAsync(Guid productId);

  /// <summary>
  /// Atomically marks the order's cart restore as done. Returns false if it was already marked.
  /// </summary>
  Task<bool> TryMarkRestoredAsync(Guid orderId);

  /// <summary>
  /// Atomically creates or reads the user's checkout attempt (<c>basket:checkout:{userId}</c>). The same fingerprint
  /// reuses the unresolved attempt's id, a different fingerprint is <see cref="CheckoutAttemptOutcome.Blocked"/> while
  /// the attempt is unresolved, and a resolved attempt is replaced by a new one holding <paramref name="candidateCheckoutId"/>.
  /// </summary>
  Task<CheckoutAttemptResult> BeginCheckoutAttemptAsync(
    Guid userId, string fingerprint, IReadOnlyList<CheckoutAttemptItem> items, Guid candidateCheckoutId);

  Task<CheckoutAttempt?> GetCheckoutAttemptAsync(Guid userId);

  /// <summary>
  /// Marks the attempt as resolved, only if it is still unresolved and still has this id, and keeps it for 7 days.
  /// Returns false when there was nothing to resolve.
  /// </summary>
  Task<bool> ResolveCheckoutAttemptAsync(Guid userId, Guid checkoutId);
}
