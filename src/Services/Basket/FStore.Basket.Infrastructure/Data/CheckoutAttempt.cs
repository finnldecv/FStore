namespace FStore.Basket.Infrastructure.Data;

public enum CheckoutAttemptState
{
  /// <summary>Created, and not yet confirmed as an order by the Order service. Never expires by itself.</summary>
  InFlight,

  /// <summary>Order confirmed it created an order. The identity is kept for <see cref="RedisBasketRepository.ResolvedRetention"/>.</summary>
  Resolved
}

public enum CheckoutAttemptOutcome
{
  /// <summary>A new attempt (new CheckoutId) was stored.</summary>
  Created,

  /// <summary>An unresolved attempt with the same fingerprint exists: its CheckoutId is reused.</summary>
  Reused,

  /// <summary>An unresolved attempt with a different fingerprint exists: the checkout must wait for it.</summary>
  Blocked
}

public sealed record CheckoutAttemptItem(Guid ProductId, int Quantity);

public sealed record CheckoutAttemptResult(CheckoutAttemptOutcome Outcome, Guid CheckoutId);

public sealed record CheckoutAttempt(
  Guid CheckoutId,
  string Fingerprint,
  CheckoutAttemptState State,
  IReadOnlyList<CheckoutAttemptItem> Items);
