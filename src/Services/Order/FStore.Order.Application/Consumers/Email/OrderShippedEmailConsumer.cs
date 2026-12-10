using FStore.EventBus.Events;
using FStore.Order.Application.Notifications;
using MassTransit;

namespace FStore.Order.Application.Consumers.Email;

/// <summary>
/// Email consumer on its own queue, separate from the saga consumers: a broken mail server fills this queue's
/// error queue and never changes or blocks an order.
/// </summary>
public class OrderShippedEmailConsumer : IConsumer<OrderShippedEvent>
{
  private readonly OrderEmailNotifier _notifier;

  public OrderShippedEmailConsumer(OrderEmailNotifier notifier) => _notifier = notifier;

  public Task Consume(ConsumeContext<OrderShippedEvent> context)
  {
    return _notifier.NotifyAsync(context.Message.OrderId, OrderEmailKind.Shipped, context.CancellationToken);
  }
}
