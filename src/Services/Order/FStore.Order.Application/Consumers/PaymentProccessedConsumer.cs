using FStore.EventBus.Events;
using FStore.Order.Application.Features.Orders.Commands.CancelOrder;
using FStore.Order.Domain.Enums;
using FStore.Order.Infrastructure.Data;
using MassTransit;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FStore.Order.Application.Consumers;

public class PaymentProcessedConsumer : IConsumer<PaymentProcessedEvent>
{
  private readonly OrderDbContext _db;
  private readonly IMediator _mediator;
  private readonly ILogger<PaymentProcessedConsumer> _logger;

  public PaymentProcessedConsumer(
    OrderDbContext db,
    IMediator mediator,
    ILogger<PaymentProcessedConsumer> logger)
  {
    _db = db;
    _mediator = mediator;
    _logger = logger;
  }

  public async Task Consume(ConsumeContext<PaymentProcessedEvent> context)
  {
    var evt = context.Message;
    var ct = context.CancellationToken;

    var order = await _db.Orders
      .Include(o => o.Items)
      .FirstOrDefaultAsync(o => o.Id == evt.OrderId, ct);

    if (order is null)
    {
      _logger.LogWarning("Payment result received for unknown order {OrderId}", evt.OrderId);
      return;
    }

    if (order.Status != OrderStatus.StockReserved)
    {
      if (order.Status == OrderStatus.Cancelled && evt.IsSuccessful)
      {
        _logger.LogWarning(
          "Payment captured for cancelled order {OrderId}. No refund flow exists yet.", order.Id);
      }
      else
      {
        _logger.LogInformation(
          "Ignoring payment result for order {OrderId} in status {Status} (already handled or out of order)",
          order.Id, order.Status);
      }
      return;
    }

    if (evt.IsSuccessful)
    {
      order.MarkAsPaid();
      await _db.SaveChangesAsync(ct);
      _logger.LogInformation("Order {OrderId} paid", order.Id);
    }
    else
    {
      await _mediator.Send(
        new CancelOrderCommand(order.Id, evt.FailureReason ?? "Payment failed"), ct);
    }
  }
}
