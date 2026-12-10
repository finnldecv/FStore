using AwesomeAssertions;
using FStore.Basket.Application.Consumers;
using FStore.Basket.Domain.Entities;
using FStore.Basket.Infrastructure.Catalog;
using FStore.Basket.Infrastructure.Data;
using FStore.EventBus.Events;
using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FStore.Basket.UnitTests.Consumers;

public class ProductPriceChangedConsumerTests
{
  [Fact]
  public async Task UpdatesCartsAndDropsTheCatalogCacheEntry()
  {
    var productId = Guid.NewGuid();
    var userId = Guid.NewGuid();
    var cart = new ShoppingCart
    {
      UserId = userId,
      Items = [new ShoppingCartItem { ProductId = productId, Price = 10m, Quantity = 1 }]
    };
    var repo = Substitute.For<IBasketRepository>();
    repo.GetUserIdsByProductAsync(productId).Returns([userId]);
    repo.GetBasketAsync(userId).Returns(cart);
    var catalog = Substitute.For<ICatalogClient>();
    var consumer = new ProductPriceChangedConsumer(repo, catalog, NullLogger<ProductPriceChangedConsumer>.Instance);

    var ctx = Substitute.For<ConsumeContext<ProductPriceChangedEvent>>();
    ctx.Message.Returns(new ProductPriceChangedEvent { ProductId = productId, OldPrice = 10m, NewPrice = 25m });

    await consumer.Consume(ctx);

    cart.Items[0].Price.Should().Be(25m);
    await repo.Received(1).SaveBasketAsync(cart);
    await catalog.Received(1).InvalidateAsync(productId);
  }

  [Theory]
  [InlineData(80.0, 80.0)]
  [InlineData(null, 100.0)]
  public async Task CartLineFollowsTheEffectivePrice(double? sale, double expected)
  {
    var productId = Guid.NewGuid();
    var userId = Guid.NewGuid();
    var cart = new ShoppingCart
    {
      UserId = userId,
      Items = [new ShoppingCartItem { ProductId = productId, Price = 50m, Quantity = 1 }]
    };
    var repo = Substitute.For<IBasketRepository>();
    repo.GetUserIdsByProductAsync(productId).Returns([userId]);
    repo.GetBasketAsync(userId).Returns(cart);
    var consumer = new ProductPriceChangedConsumer(repo, Substitute.For<ICatalogClient>(),
      NullLogger<ProductPriceChangedConsumer>.Instance);
    var ctx = Substitute.For<ConsumeContext<ProductPriceChangedEvent>>();
    ctx.Message.Returns(new ProductPriceChangedEvent
    {
      ProductId = productId, OldPrice = 100m, NewPrice = 100m, SalePrice = sale is null ? null : (decimal)sale
    });

    await consumer.Consume(ctx);

    cart.Items[0].Price.Should().Be((decimal)expected);
  }
}
