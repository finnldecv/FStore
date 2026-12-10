using FStore.Basket.Infrastructure.Data;
using FStore.EventBus.Events;
using MassTransit;
using Microsoft.Extensions.Logging;

namespace FStore.Basket.Application.Consumers;

/// <summary>
/// Order publishes this when it has created an order, so the user's in-flight checkout attempt is confirmed.
/// The event carries no CheckoutId (the contract is unchanged), so the attempt is matched by user and item list.
/// </summary>
public class OrderCreatedConsumer : IConsumer<OrderCreatedEvent>
{
  private readonly IBasketRepository _repository;
  private readonly ILogger<OrderCreatedConsumer> _logger;

  public OrderCreatedConsumer(IBasketRepository repository, ILogger<OrderCreatedConsumer> logger)
  {
    _repository = repository;
    _logger = logger;
  }

  public async Task Consume(ConsumeContext<OrderCreatedEvent> context)
  {
    var evt = context.Message;
    var attempt = await _repository.GetCheckoutAttemptAsync(evt.UserId);

    if (attempt is null || attempt.State != CheckoutAttemptState.InFlight)
      return;

    if (!SameItems(attempt.Items, evt.Items))
    {
      _logger.LogInformation(
        "Order {OrderId} does not match the in-flight checkout of user {UserId}; leaving it unresolved", evt.OrderId, evt.UserId);
      return;
    }

    if (await _repository.ResolveCheckoutAttemptAsync(evt.UserId, attempt.CheckoutId))
      _logger.LogInformation(
        "Checkout {CheckoutId} of user {UserId} confirmed by order {OrderId}", attempt.CheckoutId, evt.UserId, evt.OrderId);
  }

  private static bool SameItems(IReadOnlyList<CheckoutAttemptItem> attempt, List<OrderCreatedItem> order)
  {
    static Dictionary<Guid, int> Totals(IEnumerable<(Guid Id, int Quantity)> lines) =>
      lines.GroupBy(l => l.Id).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));

    var expected = Totals(attempt.Select(i => (i.ProductId, i.Quantity)));
    var actual = Totals(order.Select(i => (i.ProductId, i.Quantity)));

    return expected.Count == actual.Count && expected.All(e => actual.TryGetValue(e.Key, out var q) && q == e.Value);
  }
}
