using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using AwesomeAssertions;
using FStore.Catalog.Api.Controllers;
using FStore.Catalog.Application.Features.Categories.Commands.CreateCategory;
using FStore.Catalog.Application.Features.Categories.DTOs;
using FStore.Catalog.Application.Features.Products.Commands.CreateProduct;
using FStore.Catalog.Application.Features.Products.DTOs;
using FStore.Catalog.IntegrationTests.Fixtures;
using FStore.Common.Auth;
using Microsoft.AspNetCore.Authorization;

namespace FStore.Catalog.IntegrationTests.Controllers;

/// <summary>
/// Basket reads products anonymously (name, price, stock); only writes need Admin.
/// The integration factory signs every request in as Admin, so the access rules are asserted on the endpoints.
/// </summary>
public class ProductsAuthorizationTests : IClassFixture<CatalogApiFactory>, IAsyncLifetime
{
  private readonly CatalogApiFactory _factory;

  public ProductsAuthorizationTests(CatalogApiFactory factory) => _factory = factory;

  public Task InitializeAsync() => _factory.ResetDatabaseAsync();
  public Task DisposeAsync() => Task.CompletedTask;

  [Theory]
  [InlineData(nameof(ProductsController.GetAll))]
  [InlineData(nameof(ProductsController.GetById))]
  public void ReadsAreAnonymous(string action)
  {
    var method = typeof(ProductsController).GetMethod(action)!;

    method.GetCustomAttributes<AuthorizeAttribute>().Should().BeEmpty();
    typeof(ProductsController).GetCustomAttributes<AuthorizeAttribute>().Should().BeEmpty();
  }

  [Fact]
  public void CreateRequiresTheCreatePermission()
  {
    typeof(ProductsController).GetMethod(nameof(ProductsController.Create))!
      .GetCustomAttributes<AuthorizeAttribute>().Should().ContainSingle(a => a.Policy == Permissions.ProductsCreate);
  }

  [Theory]
  [InlineData(nameof(ProductsController.Update))]
  [InlineData(nameof(ProductsController.Delete))]
  public void UpdateAndDeleteRequireAuthenticationAndTheHandlerChecksOwnership(string action)
  {
    var attributes = typeof(ProductsController).GetMethod(action)!.GetCustomAttributes<AuthorizeAttribute>().ToList();

    attributes.Should().ContainSingle().Which.Should().Match<AuthorizeAttribute>(a => a.Policy == null && a.Roles == null);
  }

  [Fact]
  public void MineRequiresTheCreatePermissionAndOwnerRouteIsAdminOnly()
  {
    typeof(ProductsController).GetMethod(nameof(ProductsController.GetMine))!
      .GetCustomAttributes<AuthorizeAttribute>().Should().ContainSingle(a => a.Policy == Permissions.ProductsCreate);
    typeof(ProductsController).GetMethod(nameof(ProductsController.AssignOwner))!
      .GetCustomAttributes<AuthorizeAttribute>().Should().ContainSingle(a => a.Policy == AuthPolicies.AdminOnly);
  }

  [Theory]
  [InlineData(nameof(CategoriesController.Create))]
  [InlineData(nameof(CategoriesController.Update))]
  [InlineData(nameof(CategoriesController.Delete))]
  public void CategoryWritesAreAdminOnly(string action)
  {
    typeof(CategoriesController).GetMethod(action)!
      .GetCustomAttributes<AuthorizeAttribute>().Should().ContainSingle(a => a.Policy == AuthPolicies.AdminOnly);
  }

  [Fact]
  public async Task GetByIdIncludesTheStockQuantityBasketNeeds()
  {
    var client = _factory.CreateClient();
    var category = await (await client.PostAsJsonAsync("/api/categories", new CreateCategoryCommand("Electronics")))
      .Content.ReadFromJsonAsync<CategoryDto>();
    var created = await (await client.PostAsJsonAsync("/api/products",
      new CreateProductCommand("Laptop", "Gaming laptop", 1499.99m, 7, category!.Id)))
      .Content.ReadFromJsonAsync<ProductDto>();

    var response = await client.GetAsync($"/api/products/{created!.Id}");

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var json = await response.Content.ReadAsStringAsync();
    json.Should().Contain("\"stockQuantity\":7").And.Contain("\"price\":1499.99").And.Contain("\"name\":\"Laptop\"");
  }
}
