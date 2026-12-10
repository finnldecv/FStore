using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices.Marshalling;
using AwesomeAssertions;
using FStore.Catalog.Application.Features.Categories.Commands.CreateCategory;
using FStore.Catalog.Application.Features.Categories.DTOs;
using FStore.Catalog.Application.Features.Products.Commands.CreateProduct;
using FStore.Catalog.Application.Features.Products.Commands.UpdateProduct;
using FStore.Catalog.Application.Features.Products.DTOs;
using FStore.Catalog.IntegrationTests.Fixtures;
using FStore.Common.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace FStore.Catalog.IntegrationTests.Controllers;

public class ProductsControllerTests : IClassFixture<CatalogApiFactory>, IAsyncLifetime
{
  private readonly CatalogApiFactory _factory;
  private readonly HttpClient _client;

  public ProductsControllerTests(CatalogApiFactory factory)
  {
    _factory = factory;
    _client = factory.CreateClient();
  }

  public Task InitializeAsync()
  {
    return _factory.ResetDatabaseAsync();
  }

  public Task DisposeAsync()
  {
    return Task.CompletedTask;
  }

  [Fact]
  public async Task GetAllReturnsEmptyListWhenNoProducts()
  {
    var response = await _client.GetAsync("/api/products");
    response.StatusCode.Should().Be(HttpStatusCode.OK);

    var result = await response.Content.ReadFromJsonAsync<PagedResult<ProductDto>>();
    var products = result!.Items;
    products.Should().NotBeNull();
    products!.Should().BeEmpty();
  }

  [Fact]
  public async Task CreateThenGetByIdReturnsProduct()
  {
    var categoryResponse = await _client.PostAsJsonAsync(
        "/api/categories", new CreateCategoryCommand("Electronics"));
    var category = await categoryResponse.Content.ReadFromJsonAsync<CategoryDto>();
    var categoryId = category!.Id;

    var createCommand = new CreateProductCommand(
        "Laptop", "Gaming laptop", 1499.99m, 5, categoryId);

    var createResponse = await _client.PostAsJsonAsync("/api/products", createCommand);
    createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

    var product = await createResponse.Content.ReadFromJsonAsync<ProductDto>();
    var productId = product!.Id;

    var getResponse = await _client.GetAsync($"/api/products/{productId}");
    getResponse.StatusCode.Should().Be(HttpStatusCode.OK);

    var productGet = await getResponse.Content.ReadFromJsonAsync<ProductDto>();
    productGet.Should().NotBeNull();
    productGet!.Name.Should().Be("Laptop");
    productGet.Price.Should().Be(1499.99m);
    productGet.CategoryId.Should().Be(categoryId);
    productGet.StockQuantity.Should().Be(5);
  }

  [Fact]
  public async Task UpdateWithExistingProductReturnsNoContent()
  {
    var categoryResponse = await _client.PostAsJsonAsync(
        "/api/categories", new CreateCategoryCommand("Electronics"));
    var category = await categoryResponse.Content.ReadFromJsonAsync<CategoryDto>();
    var categoryId = category!.Id;

    var createResponse = await _client.PostAsJsonAsync("/api/products",
        new CreateProductCommand("Laptop", "X", 100m, 1, categoryId));
    var product = await createResponse.Content.ReadFromJsonAsync<ProductDto>();
    var productId = product!.Id;

    var updateCommand = new UpdateProductCommand(
        productId, "Laptop pro", "Updated", 150m, 3, categoryId);

    var updateResponse = await _client.PutAsJsonAsync(
        $"/api/products/{productId}", updateCommand);

    updateResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

    var getResponse = await _client.GetAsync($"/api/products/{productId}");
    var productGet = await getResponse.Content.ReadFromJsonAsync<ProductDto>();
    productGet!.Name.Should().Be("Laptop pro");
    productGet.Price.Should().Be(150m);
    productGet.StockQuantity.Should().Be(3);
  }

  [Fact]
  public async Task DeleteWithExistingProductReturnsNoContent()
  {
    var categoryResponse = await _client.PostAsJsonAsync(
        "/api/categories", new CreateCategoryCommand("Electronics"));
    var category = await categoryResponse.Content.ReadFromJsonAsync<CategoryDto>();
    var categoryId = category!.Id;

    var createResponse = await _client.PostAsJsonAsync("/api/products",
        new CreateProductCommand("Laptop", "X", 100m, 1, categoryId));

    createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

    var product = await createResponse.Content.ReadFromJsonAsync<ProductDto>();
    var productId = product!.Id;
    productId.Should().NotBe(Guid.Empty);

    var deleteResponse = await _client.DeleteAsync($"/api/products/{productId}");
    deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

    var getResponse = await _client.GetAsync($"/api/products/{productId}");
    getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  [Fact]
  public async Task GetByIdWithUnknownIdReturnsNotFound()
  {
    var response = await _client.GetAsync($"/api/products/{Guid.NewGuid()}");
    response.StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  [Fact]
  public async Task CreateWithInvalidDataReturnsBadRequest()
  {
    var invalid = new CreateProductCommand("", "X", -1m, -1, Guid.NewGuid());

    var response = await _client.PostAsJsonAsync("/api/products", invalid);

    response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  [Fact]
  public async Task CreatedProductReturnsItsImageUrl()
  {
    var categoryResponse = await _client.PostAsJsonAsync(
        "/api/categories", new CreateCategoryCommand("Electronics"));
    var category = await categoryResponse.Content.ReadFromJsonAsync<CategoryDto>();

    var createResponse = await _client.PostAsJsonAsync("/api/products",
        new CreateProductCommand("Laptop", "X", 100m, 1, category!.Id, "https://cdn.example.com/laptop.png"));
    createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
    var created = await createResponse.Content.ReadFromJsonAsync<ProductDto>();

    var fetched = await _client.GetFromJsonAsync<ProductDto>($"/api/products/{created!.Id}");
    fetched!.ImageUrl.Should().Be("https://cdn.example.com/laptop.png");
  }

  private async Task<Guid> NewCategoryAsync()
  {
    var category = await (await _client.PostAsJsonAsync("/api/categories", new CreateCategoryCommand("Shoes")))
      .Content.ReadFromJsonAsync<CategoryDto>();
    return category!.Id;
  }

  [Fact]
  public async Task SaleAndExtraImagesRoundTripAndPutReplacesThem()
  {
    var categoryId = await NewCategoryAsync();
    var created = await (await _client.PostAsJsonAsync("/api/products",
        new CreateProductCommand("Boot", "X", 100m, 4, categoryId, "https://i.test/0.png", 80m,
          new[] { "https://i.test/1.png", "https://i.test/2.png" })))
      .Content.ReadFromJsonAsync<ProductDto>();

    var fetched = await _client.GetFromJsonAsync<ProductDto>($"/api/products/{created!.Id}");
    fetched!.SalePrice.Should().Be(80m);
    fetched.ImageUrls.Should().Equal("https://i.test/0.png", "https://i.test/1.png", "https://i.test/2.png");
    fetched.CreatedAt.Should().BeAfter(DateTime.UtcNow.AddMinutes(-5));

    var put = await _client.PutAsJsonAsync($"/api/products/{created.Id}",
        new UpdateProductCommand(created.Id, "Boot", "X", 100m, 4, categoryId, "https://i.test/0.png", null,
          new[] { "https://i.test/9.png" }));
    put.StatusCode.Should().Be(HttpStatusCode.NoContent);

    var after = await _client.GetFromJsonAsync<ProductDto>($"/api/products/{created.Id}");
    after!.SalePrice.Should().BeNull();
    after.ImageUrls.Should().Equal("https://i.test/0.png", "https://i.test/9.png");
  }

  [Fact]
  public async Task SalePriceAtOrAbovePriceIsBadRequest()
  {
    var categoryId = await NewCategoryAsync();
    var response = await _client.PostAsJsonAsync("/api/products",
        new CreateProductCommand("Boot", "X", 100m, 4, categoryId, null, 100m));
    response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  [Fact]
  public async Task SalePriceWithThreeDecimalsIsBadRequestAndTwoIsCreated()
  {
    var categoryId = await NewCategoryAsync();
    (await _client.PostAsJsonAsync("/api/products",
        new CreateProductCommand("Boot", "X", 1m, 4, categoryId, null, 0.801m)))
      .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    (await _client.PostAsJsonAsync("/api/products",
        new CreateProductCommand("Boot", "X", 1m, 4, categoryId, null, 0.80m)))
      .StatusCode.Should().Be(HttpStatusCode.Created);
  }

  [Fact]
  public async Task SortByOrdersByEffectivePriceAndPagesStably()
  {
    var categoryId = await NewCategoryAsync();
    foreach (var (name, price, sale) in new (string, decimal, decimal?)[]
      { ("A", 90m, 50m), ("B", 60m, null), ("C", 10m, null), ("D", 60m, null), ("E", 70m, null) })
    {
      (await _client.PostAsJsonAsync("/api/products",
        new CreateProductCommand(name, "X", price, 1, categoryId, null, sale))).EnsureSuccessStatusCode();
    }

    async Task<List<string>> Get(string query)
    {
      var r = await _client.GetFromJsonAsync<PagedResult<ProductDto>>($"/api/products?{query}");
      return r!.Items.Select(i => i.Name).ToList();
    }

    (await Get("sortBy=priceAsc")).Take(2).Should().Equal("C", "A");
    (await Get("sortBy=priceDesc")).First().Should().Be("E");
    (await Get("sortBy=name")).Should().Equal("A", "B", "C", "D", "E");
    (await Get("sortBy=newest")).Should().Equal("E", "D", "C", "B", "A");
    var paged = new List<string>();
    for (var page = 1; page <= 3; page++) paged.AddRange(await Get($"sortBy=priceAsc&pageNumber={page}&pageSize=2"));
    paged.Should().Equal(await Get("sortBy=priceAsc"));
  }

  [Fact]
  public async Task UnknownSortIsBadRequest()
  {
    (await _client.GetAsync("/api/products?sortBy=cheapest")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    (await _client.GetAsync("/api/products?sortBy=99")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  [Fact]
  public async Task CreateWithJavascriptImageUrlReturnsBadRequest()
  {
    var response = await _client.PostAsJsonAsync("/api/products",
        new CreateProductCommand("Laptop", "X", 100m, 1, Guid.NewGuid(), "javascript:alert(1)"));
    response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  [Fact]
  public async Task ImageHostAllowListIsEnforcedWhenSet()
  {
    using var limited = _factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, config) =>
      config.AddInMemoryCollection(new Dictionary<string, string?>
      {
        ["ProductImages:AllowedOrigins"] = "https://images.example.com"
      })));
    var client = limited.CreateClient();

    var category = await (await client.PostAsJsonAsync("/api/categories", new CreateCategoryCommand("Electronics")))
      .Content.ReadFromJsonAsync<CategoryDto>();

    var allowed = await client.PostAsJsonAsync("/api/products",
      new CreateProductCommand("Laptop", "X", 100m, 1, category!.Id, "https://images.example.com/laptop.png"));
    allowed.StatusCode.Should().Be(HttpStatusCode.Created);

    var blocked = await client.PostAsJsonAsync("/api/products",
      new CreateProductCommand("Laptop", "X", 100m, 1, category.Id, "https://other.example.com/laptop.png"));
    blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    (await blocked.Content.ReadAsStringAsync()).Should().Contain("Image URL host is not allowed.");

    // An empty list (the default factory) accepts any host.
    var open = await _client.PostAsJsonAsync("/api/products",
      new CreateProductCommand("Laptop", "X", 100m, 1, category.Id, "https://other.example.com/laptop.png"));
    open.StatusCode.Should().Be(HttpStatusCode.Created);
  }
}
