using FStore.EventBus.Events;
using FStore.Order.Application.Features.Orders.Commands.CancelOrder;
using FStore.Order.Domain.Enums;
using FStore.Order.Infrastructure.Data;
using MassTransit;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FStore.Order.Application.Consumers;

public class StockReservationFailedConsumer : IConsumer<StockReservationFailedEvent>
{
  private readonly OrderDbContext _db;
  private readonly IMediator _mediator;
  private readonly ILogger<StockReservationFailedConsumer> _logger;

  public StockReservationFailedConsumer(
    OrderDbContext db,
    IMediator mediator,
    ILogger<StockReservationFailedConsumer> logger)
  {
    _db = db;
    _mediator = mediator;
    _logger = logger;
  }

  public async Task Consume(ConsumeContext<StockReservationFailedEvent> context)
  {
    var evt = context.Message;
    var ct = context.CancellationToken;

    _logger.LogWarning(
      "Stock reservation failed for order {OrderId}: {Reason}", evt.OrderId, evt.Reason);

    var status = await _db.Orders
      .Where(o => o.Id == evt.OrderId)
      .Select(o => (OrderStatus?)o.Status)
      .FirstOrDefaultAsync(ct);

    if (status != OrderStatus.Pending)
    {
      _logger.LogInformation(
        "Ignoring stock failure for order {OrderId} (status: {Status})", evt.OrderId, status);
      return;
    }

    await _mediator.Send(new CancelOrderCommand(evt.OrderId, evt.Reason), ct);
  }
}
