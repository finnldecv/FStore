using FStore.EventBus.Events;
using FStore.Order.Application.Notifications;
using MassTransit;

namespace FStore.Order.Application.Consumers.Email;

/// <summary>
/// Email consumer on its own queue, separate from the saga consumers: a broken mail server fills this queue's
/// error queue and never changes or blocks an order.
/// </summary>
public class OrderPaidEmailConsumer : IConsumer<PaymentProcessedEvent>
{
  private readonly OrderEmailNotifier _notifier;

  public OrderPaidEmailConsumer(OrderEmailNotifier notifier) => _notifier = notifier;

  public Task Consume(ConsumeContext<PaymentProcessedEvent> context)
  {
    // A failed payment is told to the customer by the cancellation email.
    if (!context.Message.IsSuccessful) return Task.CompletedTask;
    return _notifier.NotifyAsync(context.Message.OrderId, OrderEmailKind.Paid, context.CancellationToken);
  }
}
