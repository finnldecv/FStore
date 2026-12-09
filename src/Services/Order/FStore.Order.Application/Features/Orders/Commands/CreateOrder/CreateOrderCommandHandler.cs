using FStore.Order.Application.Features.Orders.DTOs;
using FStore.Order.Domain.Entities;
using FStore.Order.Infrastructure.Data;
using FStore.EventBus;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using FStore.EventBus.Events;

namespace FStore.Order.Application.Features.Orders.Commands.CreateOrder;

public class CreateOrderCommandHandler : IRequestHandler<CreateOrderCommand, OrderDto>
{
  private readonly OrderDbContext _db;
  private readonly IEventBus _eventBus;

  private readonly ILogger<CreateOrderCommandHandler> _logger;

  public CreateOrderCommandHandler(OrderDbContext db, IEventBus eventBus, ILogger<CreateOrderCommandHandler> logger)
  {
    _db = db;
    _eventBus = eventBus;
    _logger = logger;
  }

  public async Task<OrderDto> Handle(CreateOrderCommand request, CancellationToken ct)
  {
    // A redelivered checkout must not create a second order.
    if (request.CheckoutId is { } checkoutId)
    {
      var existing = await FindByCheckoutAsync(checkoutId, ct);
      if (existing is not null)
      {
        _logger.LogInformation("Checkout {CheckoutId} already created order {OrderId}; ignoring", checkoutId, existing.Id);
        return MapToDto(existing);
      }
    }

    var order = new OrderEntity
    {
      UserId = request.UserId,
      CheckoutId = request.CheckoutId,
      ShippingAddress = request.ShippingAddress,
      Notes = request.Notes
    };

    foreach (var item in request.Items)
    {
      order.AddItem(item.ProductId, item.ProductName, item.UnitPrice, item.Quantity);
    }

    _db.Orders.Add(order);

    // Published through the transactional outbox: the event is stored in the same save as the order,
    // so a crash cannot leave an order without its event (or an event without its order).
    await _eventBus.PublishAsync(new OrderCreatedEvent
    {
      OrderId = order.Id,
      UserId = order.UserId,
      TotalAmount = order.TotalAmount,
      Items = order.Items.Select(i => new OrderCreatedItem
      {
        ProductId = i.ProductId,
        Quantity = i.Quantity
      }).ToList()
    }, ct);

    try
    {
      await _db.SaveChangesAsync(ct);
    }
    catch (DbUpdateException ex) when (request.CheckoutId is not null && IsUniqueViolation(ex))
    {
      // Lost a race with a concurrent delivery of the same checkout. Drop what we tried to add
      // (the order and its outbox row) and return the winner.
      foreach (var entry in _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList())
      {
        entry.State = EntityState.Detached;
      }

      var winner = await FindByCheckoutAsync(request.CheckoutId.Value, ct)
        ?? throw new InvalidOperationException("Unique violation on CheckoutId but no order was found.", ex);
      _logger.LogInformation("Checkout {CheckoutId} raced; order {OrderId} already exists", request.CheckoutId, winner.Id);
      return MapToDto(winner);
    }

    return MapToDto(order);
  }

  private Task<OrderEntity?> FindByCheckoutAsync(Guid checkoutId, CancellationToken ct) =>
    _db.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.CheckoutId == checkoutId, ct);

  private static bool IsUniqueViolation(DbUpdateException ex) =>
    ex.InnerException is SqlException { Number: 2601 or 2627 };

  private static OrderDto MapToDto(OrderEntity o) => new(
      o.Id,
      o.UserId,
      o.Status.ToString(),
      o.TotalAmount,
      o.ShippingAddress,
      o.Notes,
      o.CreatedAt,
      o.Items.Select(i => new OrderItemDto(
          i.ProductId, i.ProductName, i.UnitPrice, i.Quantity, i.LineTotal)).ToList());
}