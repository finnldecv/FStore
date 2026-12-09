using AwesomeAssertions;
using FStore.Basket.Application.Features.Baskets.Commands.CheckoutBasket;
using FStore.Basket.Domain.Entities;
using FStore.Basket.Infrastructure.Catalog;
using FStore.Basket.Infrastructure.Data;
using FStore.Common.Exceptions;
using FStore.EventBus;
using FStore.EventBus.Events;
using NSubstitute;

namespace FStore.Basket.UnitTests.Features.Basket;

public class CheckoutBasketCommandHandlerTests
{
  private readonly IBasketRepository _repository = Substitute.For<IBasketRepository>();
  private readonly IEventBus _eventBus = Substitute.For<IEventBus>();
  private readonly ICatalogClient _catalog = Substitute.For<ICatalogClient>();
  private readonly CheckoutBasketCommandHandler _handler;
  private readonly Guid _userId = Guid.NewGuid();
  private readonly Guid _productId = Guid.NewGuid();

  public CheckoutBasketCommandHandlerTests()
  {
    _handler = new CheckoutBasketCommandHandler(_repository, _eventBus, _catalog);
  }

  private void CartHas(decimal staleName = 0, int quantity = 2) =>
    _repository.GetBasketAsync(_userId).Returns(new ShoppingCart
    {
      UserId = _userId,
      Items = [new ShoppingCartItem { ProductId = _productId, ProductName = "Stale", Price = 0.01m, Quantity = quantity }]
    });

  [Fact]
  public async Task PublishesFreshCatalogPricesNotTheStoredOnes()
  {
    CartHas();
    _catalog.GetProductAsync(_productId, true, Arg.Any<CancellationToken>())
      .Returns(new CatalogProduct(_productId, "Laptop", 1200m, 5));

    var result = await _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", "note"), CancellationToken.None);

    result.Should().BeTrue();
    await _eventBus.Received(1).PublishAsync(Arg.Is<BasketCheckoutEvent>(e =>
      e.UserId == _userId &&
      e.Items.Count == 1 &&
      e.Items[0].UnitPrice == 1200m &&
      e.Items[0].ProductName == "Laptop" &&
      e.Items[0].Quantity == 2), Arg.Any<CancellationToken>());
    await _repository.Received(1).DeleteBasketAsync(_userId);
  }

  [Fact]
  public async Task EachCheckoutCarriesANewNonEmptyCheckoutId()
  {
    CartHas();
    _catalog.GetProductAsync(_productId, true, Arg.Any<CancellationToken>())
      .Returns(new CatalogProduct(_productId, "Laptop", 10m, 5));
    var ids = new List<Guid>();
    await _eventBus.PublishAsync(Arg.Do<BasketCheckoutEvent>(e => ids.Add(e.CheckoutId)), Arg.Any<CancellationToken>());
    ids.Clear();

    await _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), CancellationToken.None);
    await _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), CancellationToken.None);

    ids.Should().HaveCount(2);
    ids.Should().OnlyContain(id => id != Guid.Empty);
    ids.Distinct().Should().HaveCount(2);
  }

  [Fact]
  public async Task ReFetchesWithTheCacheBypassed()
  {
    CartHas();
    _catalog.GetProductAsync(_productId, true, Arg.Any<CancellationToken>())
      .Returns(new CatalogProduct(_productId, "Laptop", 10m, 5));

    await _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), CancellationToken.None);

    await _catalog.Received(1).GetProductAsync(_productId, true, Arg.Any<CancellationToken>());
    await _catalog.DidNotReceive().GetProductAsync(_productId, false, Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task OutOfStockLineRejectsTheCheckoutAndKeepsTheCart()
  {
    CartHas(quantity: 4);
    _catalog.GetProductAsync(_productId, true, Arg.Any<CancellationToken>())
      .Returns(new CatalogProduct(_productId, "Laptop", 10m, 3));

    var act = () => _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), CancellationToken.None);

    (await act.Should().ThrowAsync<AppException>()).WithMessage("*Laptop*3*");
    await _eventBus.DidNotReceiveWithAnyArgs().PublishAsync<BasketCheckoutEvent>(default!, default);
    await _repository.DidNotReceiveWithAnyArgs().DeleteBasketAsync(default);
  }

  [Fact]
  public async Task DeletedProductRejectsTheCheckout()
  {
    CartHas();
    _catalog.GetProductAsync(_productId, true, Arg.Any<CancellationToken>()).Returns((CatalogProduct?)null);

    var act = () => _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), CancellationToken.None);

    (await act.Should().ThrowAsync<AppException>()).WithMessage("*Stale*no longer available*");
  }

  [Fact]
  public async Task CatalogOutageFailsTheCheckoutWithoutPublishing()
  {
    CartHas();
    _catalog.GetProductAsync(_productId, true, Arg.Any<CancellationToken>())
      .Returns<CatalogProduct?>(_ => throw new ServiceUnavailableException("down"));

    var act = () => _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), CancellationToken.None);

    await act.Should().ThrowAsync<ServiceUnavailableException>();
    await _eventBus.DidNotReceiveWithAnyArgs().PublishAsync<BasketCheckoutEvent>(default!, default);
  }

  [Fact]
  public async Task EmptyOrMissingBasketReturnsFalse()
  {
    _repository.GetBasketAsync(_userId).Returns((ShoppingCart?)null);

    var result = await _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), CancellationToken.None);

    result.Should().BeFalse();
  }

  [Fact]
  public async Task MissingShippingAddressIsRejected()
  {
    var act = () => _handler.Handle(new CheckoutBasketCommand(_userId, " ", null), CancellationToken.None);

    await act.Should().ThrowAsync<AppException>();
  }
}
