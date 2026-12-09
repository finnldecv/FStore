using AwesomeAssertions;
using FStore.Basket.Application.Consumers;
using FStore.Basket.Domain.Entities;
using FStore.Basket.Infrastructure.Data;
using FStore.EventBus.Events;
using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FStore.Basket.UnitTests.Consumers;

public class OrderCancelledConsumerTests
{
  private static ConsumeContext<OrderCancelledEvent> Ctx(OrderCancelledEvent evt)
  {
    var ctx = Substitute.For<ConsumeContext<OrderCancelledEvent>>();
    ctx.Message.Returns(evt);
    ctx.CancellationToken.Returns(CancellationToken.None);
    return ctx;
  }

  private static OrderCancelledEvent Event(Guid userId, params OrderCancelledItem[] items) => new()
  {
    OrderId = Guid.NewGuid(),
    UserId = userId,
    Reason = "x",
    Items = items.ToList()
  };

  [Fact]
  public async Task RestoresItemsIntoEmptyCart()
  {
    var userId = Guid.NewGuid();
    var productId = Guid.NewGuid();
    var repo = Substitute.For<IBasketRepository>();
    repo.TryMarkRestoredAsync(Arg.Any<Guid>()).Returns(true);
    repo.GetBasketAsync(userId).Returns((ShoppingCart?)null);
    var consumer = new OrderCancelledConsumer(repo, NullLogger<OrderCancelledConsumer>.Instance);

    await consumer.Consume(Ctx(Event(userId,
      new OrderCancelledItem { ProductId = productId, ProductName = "Laptop", UnitPrice = 100m, Quantity = 2 })));

    await repo.Received(1).SaveBasketAsync(Arg.Is<ShoppingCart>(c =>
      c.UserId == userId &&
      c.Items.Count == 1 &&
      c.Items[0].ProductId == productId &&
      c.Items[0].ProductName == "Laptop" &&
      c.Items[0].Price == 100m &&
      c.Items[0].Quantity == 2));
  }

  [Fact]
  public async Task MergesQuantitiesIntoExistingCartKeepingCartPriceAndName()
  {
    var userId = Guid.NewGuid();
    var shared = Guid.NewGuid();
    var other = Guid.NewGuid();
    var existing = new ShoppingCart
    {
      UserId = userId,
      Items = new List<ShoppingCartItem>
      {
        new() { ProductId = shared, ProductName = "Laptop (new)", Price = 120m, Quantity = 1 }
      }
    };
    var repo = Substitute.For<IBasketRepository>();
    repo.TryMarkRestoredAsync(Arg.Any<Guid>()).Returns(true);
    repo.GetBasketAsync(userId).Returns(existing);
    var consumer = new OrderCancelledConsumer(repo, NullLogger<OrderCancelledConsumer>.Instance);

    await consumer.Consume(Ctx(Event(userId,
      new OrderCancelledItem { ProductId = shared, ProductName = "Laptop", UnitPrice = 100m, Quantity = 2 },
      new OrderCancelledItem { ProductId = other, ProductName = "Mouse", UnitPrice = 20m, Quantity = 1 })));

    await repo.Received(1).SaveBasketAsync(Arg.Is<ShoppingCart>(c =>
      c.Items.Count == 2 &&
      c.Items.Single(i => i.ProductId == shared).Quantity == 3 &&
      c.Items.Single(i => i.ProductId == shared).Price == 120m &&
      c.Items.Single(i => i.ProductId == shared).ProductName == "Laptop (new)" &&
      c.Items.Single(i => i.ProductId == other).Quantity == 1));
  }

  [Fact]
  public async Task SecondDeliveryIsNoOp()
  {
    var userId = Guid.NewGuid();
    var repo = Substitute.For<IBasketRepository>();
    repo.TryMarkRestoredAsync(Arg.Any<Guid>()).Returns(true, false);
    repo.GetBasketAsync(userId).Returns((ShoppingCart?)null);
    var consumer = new OrderCancelledConsumer(repo, NullLogger<OrderCancelledConsumer>.Instance);
    var evt = Event(userId, new OrderCancelledItem { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 1m, Quantity = 1 });

    await consumer.Consume(Ctx(evt));
    await consumer.Consume(Ctx(evt));

    await repo.Received(1).SaveBasketAsync(Arg.Any<ShoppingCart>());
  }
}
