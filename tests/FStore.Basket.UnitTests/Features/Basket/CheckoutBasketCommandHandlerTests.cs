using AwesomeAssertions;
using FStore.Basket.Application.Features.Baskets.Commands.CheckoutBasket;
using FStore.Basket.Domain.Entities;
using FStore.Basket.Infrastructure.Catalog;
using FStore.Basket.Infrastructure.Data;
using FStore.Common.Exceptions;
using FStore.EventBus;
using FStore.EventBus.Events;
using FStore.Basket.Application;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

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
    _handler = new CheckoutBasketCommandHandler(
      _repository, _eventBus, _catalog,
      Options.Create(new BasketCheckoutOptions { PublishTimeoutSeconds = 1 }),
      NullLogger<CheckoutBasketCommandHandler>.Instance);

    // Default: a fresh attempt that takes the candidate id.
    _repository.BeginCheckoutAttemptAsync(default, default!, default!, default).ReturnsForAnyArgs(call =>
      new CheckoutAttemptResult(CheckoutAttemptOutcome.Created, call.ArgAt<Guid>(3)));
  }

  private void AttemptIs(CheckoutAttemptOutcome outcome, Guid checkoutId) =>
    _repository.BeginCheckoutAttemptAsync(default, default!, default!, default).ReturnsForAnyArgs(
      new CheckoutAttemptResult(outcome, checkoutId));

  private void CatalogHasTheProduct() =>
    _catalog.GetProductAsync(_productId, true, Arg.Any<CancellationToken>())
      .Returns(new CatalogProduct(_productId, "Laptop", 10m, 5));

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
  public async Task ASaleProductIsPublishedAtItsSalePrice()
  {
    CartHas();
    _catalog.GetProductAsync(_productId, true, Arg.Any<CancellationToken>())
      .Returns(new CatalogProduct(_productId, "Laptop", 100m, 5, SalePrice: 80m));

    await _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", "note"), CancellationToken.None);

    await _eventBus.Received(1).PublishAsync(Arg.Is<BasketCheckoutEvent>(e =>
      e.Items[0].UnitPrice == 80m), Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task ASaleThatEndedBeforeCheckoutIsRepricedToTheRegularPrice()
  {
    // The cart still holds the old sale price (0.01 in CartHas); Catalog no longer has a sale.
    CartHas();
    _catalog.GetProductAsync(_productId, true, Arg.Any<CancellationToken>())
      .Returns(new CatalogProduct(_productId, "Laptop", 100m, 5, SalePrice: null));

    await _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", "note"), CancellationToken.None);

    await _eventBus.Received(1).PublishAsync(Arg.Is<BasketCheckoutEvent>(e =>
      e.Items[0].UnitPrice == 100m), Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task TheEventCarriesTheAttemptsCheckoutIdAndAReusedIdIsPublishedAgain()
  {
    CartHas();
    CatalogHasTheProduct();
    var reused = Guid.NewGuid();
    AttemptIs(CheckoutAttemptOutcome.Reused, reused);

    await _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), CancellationToken.None);

    await _eventBus.Received(1).PublishAsync(Arg.Is<BasketCheckoutEvent>(e => e.CheckoutId == reused), Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task ANewAttemptGetsAFreshNonEmptyId()
  {
    CartHas();
    CatalogHasTheProduct();
    var ids = new List<Guid>();
    await _eventBus.PublishAsync(Arg.Do<BasketCheckoutEvent>(e => ids.Add(e.CheckoutId)), Arg.Any<CancellationToken>());
    ids.Clear();

    await _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), CancellationToken.None);
    await _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), CancellationToken.None);

    ids.Should().HaveCount(2);
    ids.Should().OnlyContain(id => id != Guid.Empty);
  }

  [Fact]
  public async Task AChangedCheckoutWhileTheLastOneIsUnresolvedIsRejectedWithoutPublishing()
  {
    CartHas();
    CatalogHasTheProduct();
    AttemptIs(CheckoutAttemptOutcome.Blocked, Guid.NewGuid());

    var act = () => _handler.Handle(new CheckoutBasketCommand(_userId, "Another street", null), CancellationToken.None);

    (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*still being confirmed*");
    await _eventBus.DidNotReceiveWithAnyArgs().PublishAsync<BasketCheckoutEvent>(default!, default);
    await _repository.DidNotReceiveWithAnyArgs().DeleteBasketAsync(default);
  }

  [Fact]
  public async Task TheFingerprintIgnoresLineOrderButNotQuantityAddressOrNotes()
  {
    var a = new CheckoutAttemptItem(Guid.Parse("00000000-0000-0000-0000-000000000001"), 1);
    var b = new CheckoutAttemptItem(Guid.Parse("00000000-0000-0000-0000-000000000002"), 2);
    var baseline = CheckoutBasketCommandHandler.Fingerprint([a, b], "1 Main St", "note");

    CheckoutBasketCommandHandler.Fingerprint([b, a], " 1 Main St ", "note ").Should().Be(baseline);
    CheckoutBasketCommandHandler.Fingerprint([a, b with { Quantity = 3 }], "1 Main St", "note").Should().NotBe(baseline);
    CheckoutBasketCommandHandler.Fingerprint([a], "1 Main St", "note").Should().NotBe(baseline);
    CheckoutBasketCommandHandler.Fingerprint([a, b], "2 Main St", "note").Should().NotBe(baseline);
    CheckoutBasketCommandHandler.Fingerprint([a, b], "1 Main St", null).Should().NotBe(baseline);
    await Task.CompletedTask;
  }

  [Fact]
  public async Task APublishThatNeverCompletesIs503WithinTheTimeoutAndKeepsTheCart()
  {
    CartHas();
    CatalogHasTheProduct();
    _eventBus.PublishAsync(Arg.Any<BasketCheckoutEvent>(), Arg.Any<CancellationToken>())
      .Returns(call => Task.Delay(Timeout.Infinite, call.Arg<CancellationToken>()));

    var started = DateTime.UtcNow;
    var act = () => _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), CancellationToken.None);

    (await act.Should().ThrowAsync<ServiceUnavailableException>()).WithMessage("*could not confirm your order*retry this checkout*");
    (DateTime.UtcNow - started).Should().BeLessThan(TimeSpan.FromSeconds(5));
    await _repository.DidNotReceiveWithAnyArgs().DeleteBasketAsync(default);
    await _repository.DidNotReceiveWithAnyArgs().ResolveCheckoutAttemptAsync(default, default);
  }

  [Fact]
  public async Task ABrokerConnectionFailureIs503AndKeepsTheCart()
  {
    CartHas();
    CatalogHasTheProduct();
    _eventBus.PublishAsync(Arg.Any<BasketCheckoutEvent>(), Arg.Any<CancellationToken>())
      .ThrowsAsync(new InvalidOperationException("broker unreachable"));

    var act = () => _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), CancellationToken.None);

    await act.Should().ThrowAsync<ServiceUnavailableException>();
    await _repository.DidNotReceiveWithAnyArgs().DeleteBasketAsync(default);
  }

  [Fact]
  public async Task TheCallersOwnCancellationIsNotTurnedInto503()
  {
    CartHas();
    CatalogHasTheProduct();
    _eventBus.PublishAsync(Arg.Any<BasketCheckoutEvent>(), Arg.Any<CancellationToken>())
      .Returns(call => Task.Delay(Timeout.Infinite, call.Arg<CancellationToken>()));
    using var cts = new CancellationTokenSource();
    cts.CancelAfter(TimeSpan.FromMilliseconds(100));

    var act = () => _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), cts.Token);

    await act.Should().ThrowAsync<OperationCanceledException>();
  }

  [Fact]
  public async Task ASuccessfulPublishDeletesTheCartButLeavesTheAttemptInFlight()
  {
    CartHas();
    CatalogHasTheProduct();

    await _handler.Handle(new CheckoutBasketCommand(_userId, "1 Main St", null), CancellationToken.None);

    await _repository.Received(1).DeleteBasketAsync(_userId);
    await _repository.DidNotReceiveWithAnyArgs().ResolveCheckoutAttemptAsync(default, default);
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
