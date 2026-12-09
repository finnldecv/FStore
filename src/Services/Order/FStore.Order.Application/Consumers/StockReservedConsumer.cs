using FStore.EventBus;
using FStore.EventBus.Events;
using FStore.Order.Domain.Enums;
using FStore.Order.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FStore.Order.Application.Consumers;

public class StockReservedConsumer : IConsumer<StockReservedEvent>
{
  private readonly OrderDbContext _db;
  private readonly IEventBus _eventBus;
  private readonly ILogger<StockReservedConsumer> _logger;

  public StockReservedConsumer(
    OrderDbContext db,
    IEventBus eventBus,
    ILogger<StockReservedConsumer> logger)
  {
    _db = db;
    _eventBus = eventBus;
    _logger = logger;
  }

  public async Task Consume(ConsumeContext<StockReservedEvent> context)
  {
    var ct = context.CancellationToken;
    var orderId = context.Message.OrderId;

    var order = await _db.Orders
      .Include(o => o.Items)
      .FirstOrDefaultAsync(o => o.Id == orderId, ct);

    if (order is null)
    {
      _logger.LogWarning("Stock reserved for unknown order {OrderId}", orderId);
      return;
    }

    switch (order.Status)
    {
      case OrderStatus.Pending:
        order.MarkAsStockReserved();
        await _db.SaveChangesAsync(ct);
        break;

      case OrderStatus.StockReserved:
        // Redelivery: re-publish; Payment is idempotent.
        break;

      default:
        _logger.LogInformation(
          "Ignoring stock reservation for order {OrderId} in status {Status}", orderId, order.Status);
        return;
    }

    await _eventBus.PublishAsync(new OrderConfirmedEvent
    {
      OrderId = order.Id,
      UserId = order.UserId,
      TotalAmount = order.TotalAmount
    }, ct);
  }
}
