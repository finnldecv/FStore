using FStore.Basket.Domain.Entities;
using FStore.Basket.Infrastructure.Data;
using FStore.EventBus.Events;
using MassTransit;
using Microsoft.Extensions.Logging;

namespace FStore.Basket.Application.Consumers;

public class OrderCancelledConsumer : IConsumer<OrderCancelledEvent>
{
  private readonly IBasketRepository _repository;
  private readonly ILogger<OrderCancelledConsumer> _logger;

  public OrderCancelledConsumer(
      IBasketRepository repository,
      ILogger<OrderCancelledConsumer> logger)
  {
    _repository = repository;
    _logger = logger;
  }

  public async Task Consume(ConsumeContext<OrderCancelledEvent> context)
  {
    var evt = context.Message;

    // Idempotency guard: restore the cart once per cancelled order.
    if (!await _repository.TryMarkRestoredAsync(evt.OrderId))
    {
      _logger.LogInformation("Cart for cancelled order {OrderId} already restored; skipping", evt.OrderId);
      return;
    }

    var cart = await _repository.GetBasketAsync(evt.UserId)
      ?? new ShoppingCart { UserId = evt.UserId };

    foreach (var item in evt.Items)
    {
      var existing = cart.Items.FirstOrDefault(i => i.ProductId == item.ProductId);
      if (existing is not null)
      {
        // Keep the cart's current name and price; only add the quantity.
        existing.Quantity += item.Quantity;
      }
      else
      {
        cart.Items.Add(new ShoppingCartItem
        {
          ProductId = item.ProductId,
          ProductName = item.ProductName,
          Price = item.UnitPrice,
          Quantity = item.Quantity
        });
      }
    }

    await _repository.SaveBasketAsync(cart);

    _logger.LogInformation(
      "Restored {ItemCount} item(s) to cart of user {UserId} after order {OrderId} was cancelled",
      evt.Items.Count, evt.UserId, evt.OrderId);
  }
}
