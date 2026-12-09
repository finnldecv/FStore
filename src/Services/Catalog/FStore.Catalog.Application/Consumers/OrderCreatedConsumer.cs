using FStore.Catalog.Domain.Entities;
using FStore.Catalog.Infrastructure.Data;
using FStore.EventBus;
using FStore.EventBus.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FStore.Catalog.Application.Consumers;

public class OrderCreatedConsumer : IConsumer<OrderCreatedEvent>
{
  private readonly CatalogDbContext _db;
  private readonly IEventBus _eventBus;
  private readonly ILogger<OrderCreatedConsumer> _logger;

  public OrderCreatedConsumer(CatalogDbContext db, IEventBus eventBus, ILogger<OrderCreatedConsumer> logger)
  {
    _db = db;
    _eventBus = eventBus;
    _logger = logger;
  }

  public async Task Consume(ConsumeContext<OrderCreatedEvent> context)
  {
    var evt = context.Message;
    var ct = context.CancellationToken;

    // Redelivery: stock was already reserved for this order.
    if (await _db.StockReservations.AnyAsync(r => r.OrderId == evt.OrderId, ct))
    {
      _logger.LogInformation("Stock already reserved for order {OrderId}; re-publishing", evt.OrderId);
      await _eventBus.PublishAsync(new StockReservedEvent { OrderId = evt.OrderId }, ct);
      return;
    }

    // One entry per product, even if the order lists a product twice.
    var wanted = evt.Items
      .GroupBy(i => i.ProductId)
      .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

    var productIds = wanted.Keys.ToList();
    var products = await _db.Products
      .Where(p => productIds.Contains(p.Id))
      .ToDictionaryAsync(p => p.Id, ct);

    var shortOf = new List<string>();
    foreach (var (productId, quantity) in wanted)
    {
      if (!products.TryGetValue(productId, out var product))
      {
        shortOf.Add(productId.ToString());
      }
      else if (!product.ReserveStock(quantity))
      {
        shortOf.Add(product.Name);
      }
    }

    if (shortOf.Count > 0)
    {
      // All or nothing: discard the in-memory stock changes of the products that did fit.
      // Detach only the products: the inbox filter also tracks its own state in this context.
      foreach (var entry in _db.ChangeTracker.Entries<Product>().ToList())
      {
        entry.State = EntityState.Detached;
      }

      _logger.LogWarning("Insufficient stock for order {OrderId}: {Products}", evt.OrderId, shortOf);
      await _eventBus.PublishAsync(new StockReservationFailedEvent
      {
        OrderId = evt.OrderId,
        Reason = $"Insufficient stock for {string.Join(", ", shortOf)}"
      }, ct);
      return;
    }

    foreach (var (productId, quantity) in wanted)
    {
      _db.StockReservations.Add(StockReservation.Create(evt.OrderId, productId, quantity));
    }

    // Single save: stock and reservations commit together. A concurrent stock change
    // raises DbUpdateConcurrencyException and the consumer is retried.
    await _db.SaveChangesAsync(ct);

    await _eventBus.PublishAsync(new StockReservedEvent { OrderId = evt.OrderId }, ct);
  }
}
