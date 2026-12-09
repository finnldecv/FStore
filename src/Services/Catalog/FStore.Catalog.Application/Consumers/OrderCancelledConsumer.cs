using FStore.Catalog.Domain.Entities;
using FStore.Catalog.Infrastructure.Data;
using FStore.EventBus.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FStore.Catalog.Application.Consumers;

public class OrderCancelledConsumer : IConsumer<OrderCancelledEvent>
{
  private readonly CatalogDbContext _db;
  private readonly ILogger<OrderCancelledConsumer> _logger;

  public OrderCancelledConsumer(CatalogDbContext db, ILogger<OrderCancelledConsumer> logger)
  {
    _db = db;
    _logger = logger;
  }

  public async Task Consume(ConsumeContext<OrderCancelledEvent> context)
  {
    var orderId = context.Message.OrderId;
    var ct = context.CancellationToken;

    var reservations = await _db.StockReservations
      .Where(r => r.OrderId == orderId && r.Status == StockReservationStatus.Reserved)
      .ToListAsync(ct);

    if (reservations.Count == 0)
    {
      _logger.LogInformation("No reserved stock to release for order {OrderId}", orderId);
      return;
    }

    var productIds = reservations.Select(r => r.ProductId).ToList();
    var products = await _db.Products
      .Where(p => productIds.Contains(p.Id))
      .ToDictionaryAsync(p => p.Id, ct);

    foreach (var reservation in reservations)
    {
      if (products.TryGetValue(reservation.ProductId, out var product))
      {
        product.ReleaseStock(reservation.Quantity);
      }
      else
      {
        _logger.LogWarning(
          "Product {ProductId} no longer exists; cannot release {Quantity} for order {OrderId}",
          reservation.ProductId, reservation.Quantity, orderId);
      }

      reservation.MarkReleased();
    }

    await _db.SaveChangesAsync(ct);

    _logger.LogInformation("Released stock for order {OrderId}", orderId);
  }
}
