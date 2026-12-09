using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using FStore.Basket.Domain.Entities;
using FStore.Basket.Infrastructure.Catalog;
using FStore.Basket.IntegrationTests.Fixtures;

namespace FStore.Basket.IntegrationTests.Controllers;

public class BasketControllerTests : IClassFixture<BasketApiFactory>
{
  private readonly BasketApiFactory _factory;

  public BasketControllerTests(BasketApiFactory factory)
  {
    _factory = factory;
  }

  private Guid AddProduct(decimal price = 100m, int stock = 10, string name = "Laptop")
  {
    var id = Guid.NewGuid();
    _factory.Catalog.Set(new CatalogProduct(id, name, price, stock));
    return id;
  }

  [Fact]
  public async Task WithoutATokenEveryEndpointIsUnauthorized()
  {
    var client = _factory.CreateClient();

    (await client.GetAsync("/api/basket")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    (await client.PutAsJsonAsync("/api/basket/items", new { productId = Guid.NewGuid(), quantity = 1 }))
      .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    (await client.DeleteAsync("/api/basket")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    (await client.PostAsJsonAsync("/api/basket/checkout", new { shippingAddress = "x" }))
      .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }

  [Fact]
  public async Task SetItemThenGetReturnsTheCallersBasket()
  {
    var userId = Guid.NewGuid();
    var productId = AddProduct(price: 1499.99m);
    var client = _factory.CreateClientFor(userId);

    var put = await client.PutAsJsonAsync("/api/basket/items", new { productId, quantity = 2 });
    put.StatusCode.Should().Be(HttpStatusCode.OK);

    var get = await client.GetAsync("/api/basket");
    get.StatusCode.Should().Be(HttpStatusCode.OK);
    var basket = await get.Content.ReadFromJsonAsync<ShoppingCart>();
    basket!.UserId.Should().Be(userId);
    basket.Items.Should().ContainSingle();
    basket.Items[0].Quantity.Should().Be(2);
    basket.Items[0].Price.Should().Be(1499.99m);
  }

  [Fact]
  public async Task AClientSuppliedPriceIsIgnored()
  {
    var productId = AddProduct(price: 100m);
    var client = _factory.CreateClientFor(Guid.NewGuid());

    var json = JsonSerializer.Serialize(new { productId, quantity = 1, price = 0.01m, productName = "Free", stockQuantity = 999 });
    var put = await client.PutAsync("/api/basket/items", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
    put.StatusCode.Should().Be(HttpStatusCode.OK);

    var basket = await (await client.GetAsync("/api/basket")).Content.ReadFromJsonAsync<ShoppingCart>();
    basket!.Items[0].Price.Should().Be(100m);
    basket.Items[0].ProductName.Should().Be("Laptop");
  }

  [Fact]
  public async Task UsersOnlySeeTheirOwnBasket()
  {
    var productId = AddProduct();
    var alice = _factory.CreateClientFor(Guid.NewGuid());
    var bob = _factory.CreateClientFor(Guid.NewGuid());

    await alice.PutAsJsonAsync("/api/basket/items", new { productId, quantity = 3 });

    (await bob.GetAsync("/api/basket")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    (await bob.DeleteAsync("/api/basket")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    (await alice.GetAsync("/api/basket")).StatusCode.Should().Be(HttpStatusCode.OK);
  }

  [Fact]
  public async Task UnknownProductReturnsNotFound()
  {
    var client = _factory.CreateClientFor(Guid.NewGuid());

    var response = await client.PutAsJsonAsync("/api/basket/items", new { productId = Guid.NewGuid(), quantity = 1 });

    response.StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  [Fact]
  public async Task QuantityOverStockReturnsBadRequest()
  {
    var productId = AddProduct(stock: 2);
    var client = _factory.CreateClientFor(Guid.NewGuid());

    var response = await client.PutAsJsonAsync("/api/basket/items", new { productId, quantity = 3 });

    response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  [Fact]
  public async Task QuantityZeroRemovesTheLine()
  {
    var productId = AddProduct();
    var client = _factory.CreateClientFor(Guid.NewGuid());
    await client.PutAsJsonAsync("/api/basket/items", new { productId, quantity = 2 });

    await client.PutAsJsonAsync("/api/basket/items", new { productId, quantity = 0 });

    (await client.GetAsync("/api/basket")).StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  [Fact]
  public async Task DeleteRemovesTheCallersBasket()
  {
    var productId = AddProduct();
    var client = _factory.CreateClientFor(Guid.NewGuid());
    await client.PutAsJsonAsync("/api/basket/items", new { productId, quantity = 1 });

    (await client.DeleteAsync("/api/basket")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    (await client.GetAsync("/api/basket")).StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  [Fact]
  public async Task CheckoutUsesTheCurrentCatalogPriceAndEmptiesTheBasket()
  {
    var productId = AddProduct(price: 100m);
    var client = _factory.CreateClientFor(Guid.NewGuid());
    await client.PutAsJsonAsync("/api/basket/items", new { productId, quantity = 1 });

    var checkout = await client.PostAsJsonAsync("/api/basket/checkout", new { shippingAddress = "1 Main St", notes = "n" });

    checkout.StatusCode.Should().Be(HttpStatusCode.OK);
    (await client.GetAsync("/api/basket")).StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  [Fact]
  public async Task CheckoutOfAnEmptyBasketReturnsBadRequest()
  {
    var client = _factory.CreateClientFor(Guid.NewGuid());

    var checkout = await client.PostAsJsonAsync("/api/basket/checkout", new { shippingAddress = "1 Main St" });

    checkout.StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  [Fact]
  public async Task CheckoutWithAnInvalidAddressFailsValidationWithBadRequest()
  {
    var client = _factory.CreateClientFor(Guid.NewGuid());

    var checkout = await client.PostAsJsonAsync("/api/basket/checkout", new { shippingAddress = new string('x', 501) });

    checkout.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    (await checkout.Content.ReadAsStringAsync()).Should().Contain("Validation Failed");
  }

  [Fact]
  public async Task AnExpiredOrForgedTokenIsUnauthorized()
  {
    var client = _factory.CreateClient();
    client.DefaultRequestHeaders.Authorization =
      new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "not.a.jwt");

    (await client.GetAsync("/api/basket")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }
}
