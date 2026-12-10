using AwesomeAssertions;
using FStore.Basket.Application.Features.Baskets.Commands.SetBasketItem;
using FStore.Basket.Domain.Entities;
using FStore.Basket.Infrastructure.Catalog;
using FStore.Basket.Infrastructure.Data;
using FStore.Common.Exceptions;
using NSubstitute;

namespace FStore.Basket.UnitTests.Features.Basket;

public class SetBasketItemCommandHandlerTests
{
  private readonly IBasketRepository _repository = Substitute.For<IBasketRepository>();
  private readonly ICatalogClient _catalog = Substitute.For<ICatalogClient>();
  private readonly SetBasketItemCommandHandler _handler;
  private readonly Guid _userId = Guid.NewGuid();
  private readonly Guid _productId = Guid.NewGuid();

  public SetBasketItemCommandHandlerTests()
  {
    _handler = new SetBasketItemCommandHandler(_repository, _catalog);
  }

  private void CatalogHas(decimal price = 100m, int stock = 10, string name = "Laptop") =>
    _catalog.GetProductAsync(_productId, Arg.Any<bool>(), Arg.Any<CancellationToken>())
      .Returns(new CatalogProduct(_productId, name, price, stock));

  [Fact]
  public async Task NewLineUsesTheCatalogNameAndPrice()
  {
    CatalogHas(price: 1499.99m, name: "Laptop");
    _repository.GetBasketAsync(_userId).Returns((ShoppingCart?)null);

    var cart = await _handler.Handle(new SetBasketItemCommand(_userId, _productId, 2), CancellationToken.None);

    cart.Items.Should().ContainSingle();
    cart.Items[0].Price.Should().Be(1499.99m);
    cart.Items[0].ProductName.Should().Be("Laptop");
    cart.Items[0].Quantity.Should().Be(2);
    await _repository.Received(1).SaveBasketAsync(cart);
  }

  [Fact]
  public async Task ExistingLineIsUpdatedAndRepricedWithoutDuplicating()
  {
    CatalogHas(price: 80m);
    var existing = new ShoppingCart
    {
      UserId = _userId,
      Items = [new ShoppingCartItem { ProductId = _productId, ProductName = "Old", Price = 0.01m, Quantity = 1 }]
    };
    _repository.GetBasketAsync(_userId).Returns(existing);

    var cart = await _handler.Handle(new SetBasketItemCommand(_userId, _productId, 3), CancellationToken.None);

    cart.Items.Should().ContainSingle();
    cart.Items[0].Price.Should().Be(80m);
    cart.Items[0].ProductName.Should().Be("Laptop");
    cart.Items[0].Quantity.Should().Be(3);
  }

  [Fact]
  public async Task OtherLinesAreLeftUntouched()
  {
    CatalogHas();
    var other = new ShoppingCartItem { ProductId = Guid.NewGuid(), ProductName = "Mouse", Price = 5m, Quantity = 1 };
    _repository.GetBasketAsync(_userId).Returns(new ShoppingCart { UserId = _userId, Items = [other] });

    var cart = await _handler.Handle(new SetBasketItemCommand(_userId, _productId, 1), CancellationToken.None);

    cart.Items.Should().HaveCount(2);
    cart.Items.Should().Contain(i => i.ProductId == other.ProductId && i.Price == 5m);
  }

  [Fact]
  public async Task UnknownProductIsNotFound()
  {
    _catalog.GetProductAsync(_productId, Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns((CatalogProduct?)null);
    _repository.GetBasketAsync(_userId).Returns((ShoppingCart?)null);

    var act = () => _handler.Handle(new SetBasketItemCommand(_userId, _productId, 1), CancellationToken.None);

    await act.Should().ThrowAsync<NotFoundException>();
    await _repository.DidNotReceiveWithAnyArgs().SaveBasketAsync(default!);
  }

  [Fact]
  public async Task QuantityOverStockIsRejectedNamingTheProductAndStock()
  {
    CatalogHas(stock: 3, name: "Laptop");
    _repository.GetBasketAsync(_userId).Returns((ShoppingCart?)null);

    var act = () => _handler.Handle(new SetBasketItemCommand(_userId, _productId, 4), CancellationToken.None);

    (await act.Should().ThrowAsync<AppException>()).WithMessage("*3*Laptop*");
    await _repository.DidNotReceiveWithAnyArgs().SaveBasketAsync(default!);
  }

  [Fact]
  public async Task QuantityZeroRemovesTheLineWithoutCallingCatalog()
  {
    var other = new ShoppingCartItem { ProductId = Guid.NewGuid(), ProductName = "Mouse", Price = 5m, Quantity = 1 };
    var existing = new ShoppingCart
    {
      UserId = _userId,
      Items = [new ShoppingCartItem { ProductId = _productId, Quantity = 2 }, other]
    };
    _repository.GetBasketAsync(_userId).Returns(existing);

    var cart = await _handler.Handle(new SetBasketItemCommand(_userId, _productId, 0), CancellationToken.None);

    cart.Items.Should().ContainSingle().Which.ProductId.Should().Be(other.ProductId);
    await _catalog.DidNotReceiveWithAnyArgs().GetProductAsync(default, default, default);
  }

  [Fact]
  public async Task RemovingTheLastLineDeletesTheBasket()
  {
    _repository.GetBasketAsync(_userId).Returns(new ShoppingCart
    {
      UserId = _userId,
      Items = [new ShoppingCartItem { ProductId = _productId, Quantity = 1 }]
    });

    var cart = await _handler.Handle(new SetBasketItemCommand(_userId, _productId, 0), CancellationToken.None);

    cart.Items.Should().BeEmpty();
    await _repository.Received(1).DeleteBasketAsync(_userId);
  }

  [Theory]
  [InlineData(-1)]
  [InlineData(100)]
  public async Task QuantityOutOfRangeIsRejected(int quantity)
  {
    var act = () => _handler.Handle(new SetBasketItemCommand(_userId, _productId, quantity), CancellationToken.None);

    await act.Should().ThrowAsync<AppException>();
  }

  [Fact]
  public async Task CatalogOutageSurfacesAndLeavesTheCartUnchanged()
  {
    _catalog.GetProductAsync(_productId, Arg.Any<bool>(), Arg.Any<CancellationToken>())
      .Returns<CatalogProduct?>(_ => throw new ServiceUnavailableException("down"));
    _repository.GetBasketAsync(_userId).Returns((ShoppingCart?)null);

    var act = () => _handler.Handle(new SetBasketItemCommand(_userId, _productId, 1), CancellationToken.None);

    await act.Should().ThrowAsync<ServiceUnavailableException>();
    await _repository.DidNotReceiveWithAnyArgs().SaveBasketAsync(default!);
  }

  [Fact]
  public async Task ASaleProductIsAddedAtItsSalePrice()
  {
    _catalog.GetProductAsync(_productId, Arg.Any<bool>(), Arg.Any<CancellationToken>())
      .Returns(new CatalogProduct(_productId, "Laptop", 100m, 10, SalePrice: 79.5m));
    _repository.GetBasketAsync(_userId).Returns((ShoppingCart?)null);

    var cart = await _handler.Handle(new SetBasketItemCommand(_userId, _productId, 1), CancellationToken.None);

    cart.Items[0].Price.Should().Be(79.5m);
  }
}
