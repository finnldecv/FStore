using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using FStore.Catalog.Application.Features.Products.Commands.CreateProduct;
using FStore.Catalog.Application.Features.Products.Commands.DeleteProduct;
using FStore.Catalog.Application.Features.Products.Commands.UpdateProduct;
using FStore.Catalog.Application.Features.Products.DTOs;
using FStore.Catalog.Domain.Entities;
using FStore.Catalog.Domain.ValueObjects;
using FStore.Catalog.Infrastructure.Data;
using FStore.Catalog.IntegrationTests.Auth;
using FStore.Catalog.IntegrationTests.Fixtures;
using FStore.Common.Auth;
using FStore.Common.Exceptions;
using FStore.Common.Models;
using FStore.EventBus;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace FStore.Catalog.IntegrationTests.Controllers;

public class ProductOwnershipApiTests : IClassFixture<CatalogApiFactory>, IAsyncLifetime
{
  private static readonly Guid VendorId = Guid.Parse("00000000-0000-4000-8000-000000000001");
  private static readonly Guid OtherVendorId = Guid.Parse("00000000-0000-4000-8000-000000000002");

  private readonly CatalogApiFactory _factory;
  private Guid _categoryId;

  public ProductOwnershipApiTests(CatalogApiFactory factory) => _factory = factory;

  public async Task InitializeAsync()
  {
    await _factory.ResetDatabaseAsync();
    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    var category = new Category("Gear");
    db.Categories.Add(category);
    await db.SaveChangesAsync();
    _categoryId = category.Id;
  }

  public Task DisposeAsync() => Task.CompletedTask;

  private async Task<Guid> SeedAsync(Guid? owner, string name = "Seeded")
  {
    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    var product = new Product
    {
      Name = name, Description = "D", Price = Money.Usd(50m), StockQuantity = 4, CategoryId = _categoryId
    };
    product.AssignOwner(owner);
    db.Products.Add(product);
    await db.SaveChangesAsync();
    return product.Id;
  }

  private async Task<Guid?> OwnerInDbAsync(Guid id)
  {
    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    return await db.Products.Where(p => p.Id == id).Select(p => p.OwnerId).SingleAsync();
  }

  private HttpClient Caller(string who) => who switch
  {
    "admin" => _factory.CreateClientAs("Admin"),
    "vendor" => _factory.CreateClientAs("Customer,Vendor", VendorId),
    "customer" => _factory.CreateClientAs("Customer", Guid.NewGuid()),
    "anonymous" => _factory.CreateAnonymousClient(),
    _ => throw new ArgumentException(who)
  };

  private UpdateProductCommand Update(Guid id) => new(id, "Edited", "D", 50m, 4, _categoryId);

  // Rows: caller, target (own / other / unowned), expected update status, expected delete status.
  [Theory]
  [InlineData("admin", "own", 200, 204)]
  [InlineData("admin", "other", 200, 204)]
  [InlineData("admin", "unowned", 200, 204)]
  [InlineData("vendor", "own", 200, 204)]
  [InlineData("vendor", "other", 403, 403)]
  [InlineData("vendor", "unowned", 403, 403)]
  [InlineData("customer", "own", 403, 403)]
  [InlineData("customer", "other", 403, 403)]
  [InlineData("customer", "unowned", 403, 403)]
  [InlineData("anonymous", "own", 401, 401)]
  [InlineData("anonymous", "other", 401, 401)]
  [InlineData("anonymous", "unowned", 401, 401)]
  public async Task UpdateAndDeleteFollowTheMatrix(string who, string target, int expectedUpdate, int expectedDelete)
  {
    Guid? Owner() => target switch { "own" => VendorId, "other" => OtherVendorId, _ => null };
    // A customer "owns" the row only to prove that ownership alone gives them nothing.
    var client = Caller(who);
    var updateId = await SeedAsync(who == "customer" && target == "own" ? Guid.NewGuid() : Owner());
    var deleteId = await SeedAsync(Owner(), "ToDelete");

    var put = await client.PutAsJsonAsync($"/api/products/{updateId}", Update(updateId));
    var delete = await client.DeleteAsync($"/api/products/{deleteId}");

    ((int)put.StatusCode).Should().Be(expectedUpdate);
    ((int)delete.StatusCode).Should().Be(expectedDelete);
  }

  [Fact]
  public async Task AMissingProductIs404ForAnyAuthenticatedCaller()
  {
    var id = Guid.NewGuid();
    foreach (var who in new[] { "admin", "vendor" })
    {
      (await Caller(who).PutAsJsonAsync($"/api/products/{id}", Update(id))).StatusCode.Should().Be(HttpStatusCode.NotFound);
      (await Caller(who).DeleteAsync($"/api/products/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
  }

  [Fact]
  public async Task AForbiddenUpdateChangesNothing()
  {
    var id = await SeedAsync(OtherVendorId);

    await Caller("vendor").PutAsJsonAsync($"/api/products/{id}", Update(id));

    var product = await (await _factory.CreateClient().GetAsync($"/api/products/{id}")).Content.ReadFromJsonAsync<ProductDto>();
    product!.Name.Should().Be("Seeded");
  }

  [Fact]
  public async Task AVendorCreatesAProductOwnedByThem_AndCannotChooseTheOwner()
  {
    var body = new
    {
      name = "Mat", description = "D", price = 20m, stockQuantity = 5, categoryId = _categoryId,
      ownerId = OtherVendorId
    };

    var response = await Caller("vendor").PostAsJsonAsync("/api/products", body);

    response.StatusCode.Should().Be(HttpStatusCode.Created);
    var created = await response.Content.ReadFromJsonAsync<ProductDto>();
    created!.OwnerId.Should().Be(VendorId);
    (await OwnerInDbAsync(created.Id)).Should().Be(VendorId);
  }

  [Fact]
  public async Task AnUpdateCannotChangeTheOwner()
  {
    var id = await SeedAsync(VendorId);
    var body = new
    {
      id, name = "Edited", description = "D", price = 50m, stockQuantity = 4, categoryId = _categoryId,
      ownerId = OtherVendorId
    };

    (await Caller("vendor").PutAsJsonAsync($"/api/products/{id}", body)).StatusCode.Should().Be(HttpStatusCode.OK);

    (await OwnerInDbAsync(id)).Should().Be(VendorId);
  }

  [Fact]
  public async Task ACustomerCannotCreate_AndAnonymousGets401()
  {
    var body = new CreateProductCommand("Mat", "D", 20m, 5, _categoryId);

    (await Caller("customer").PostAsJsonAsync("/api/products", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    (await Caller("anonymous").PostAsJsonAsync("/api/products", body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }

  // ---- mine ----

  [Fact]
  public async Task MineNeedsAVendorOrAdminToken()
  {
    (await Caller("anonymous").GetAsync("/api/products/mine")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    (await Caller("customer").GetAsync("/api/products/mine")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
  }

  [Fact]
  public async Task MineListsOnlyTheCallersProductsWithTheirOwnerId()
  {
    await SeedAsync(VendorId, "A");
    await SeedAsync(VendorId, "B");
    await SeedAsync(OtherVendorId, "Foreign");
    await SeedAsync(null, "Unowned");

    var page = await (await Caller("vendor").GetAsync("/api/products/mine?pageSize=1"))
      .Content.ReadFromJsonAsync<PagedResult<ProductDto>>();

    page!.TotalCount.Should().Be(2);
    page.Items.Should().ContainSingle().Which.OwnerId.Should().Be(VendorId);
    page.TotalPages.Should().Be(2);
  }

  [Fact]
  public async Task MineCapsThePageSizeAtFifty()
  {
    var page = await (await Caller("vendor").GetAsync("/api/products/mine?pageSize=500"))
      .Content.ReadFromJsonAsync<PagedResult<ProductDto>>();

    page!.PageSize.Should().Be(50);
  }

  // ---- owner route ----

  [Fact]
  public async Task OnlyAnAdminCanUseTheOwnerRoute()
  {
    var id = await SeedAsync(null);
    var body = new { ownerId = VendorId };

    (await Caller("vendor").PutAsJsonAsync($"/api/products/{id}/owner", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    (await Caller("customer").PutAsJsonAsync($"/api/products/{id}/owner", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    (await Caller("anonymous").PutAsJsonAsync($"/api/products/{id}/owner", body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    (await OwnerInDbAsync(id)).Should().BeNull();
  }

  [Fact]
  public async Task AnAdminAssignsAndClearsTheOwner_AndTheVendorGainsAndLosesAccess()
  {
    var id = await SeedAsync(null);
    var vendor = Caller("vendor");
    (await vendor.PutAsJsonAsync($"/api/products/{id}", Update(id))).StatusCode.Should().Be(HttpStatusCode.Forbidden);

    var assign = await Caller("admin").PutAsJsonAsync($"/api/products/{id}/owner", new { ownerId = VendorId });
    assign.StatusCode.Should().Be(HttpStatusCode.OK);
    (await assign.Content.ReadFromJsonAsync<ProductDto>())!.OwnerId.Should().Be(VendorId);
    (await vendor.PutAsJsonAsync($"/api/products/{id}", Update(id))).StatusCode.Should().Be(HttpStatusCode.OK);

    (await Caller("admin").PutAsJsonAsync($"/api/products/{id}/owner", new { ownerId = (Guid?)null }))
      .StatusCode.Should().Be(HttpStatusCode.OK);
    (await OwnerInDbAsync(id)).Should().BeNull();
    (await vendor.PutAsJsonAsync($"/api/products/{id}", Update(id))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
  }

  [Fact]
  public async Task TheOwnerRouteIs404ForAMissingProduct()
  {
    (await Caller("admin").PutAsJsonAsync($"/api/products/{Guid.NewGuid()}/owner", new { ownerId = VendorId }))
      .StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  // ---- ownerId in ProductDto ----

  [Fact]
  public async Task TheOwnerIdIsShownOnlyToAnAdminOnThePublicReads()
  {
    var id = await SeedAsync(VendorId);

    foreach (var who in new[] { "anonymous", "customer", "vendor" })
    {
      var client = Caller(who);
      (await (await client.GetAsync($"/api/products/{id}")).Content.ReadFromJsonAsync<ProductDto>())!.OwnerId
        .Should().BeNull(who);
      (await (await client.GetAsync("/api/products")).Content.ReadFromJsonAsync<PagedResult<ProductDto>>())!
        .Items.Should().OnlyContain(p => p.OwnerId == null, who);
    }

    var admin = Caller("admin");
    (await (await admin.GetAsync($"/api/products/{id}")).Content.ReadFromJsonAsync<ProductDto>())!.OwnerId.Should().Be(VendorId);
    (await (await admin.GetAsync("/api/products")).Content.ReadFromJsonAsync<PagedResult<ProductDto>>())!
      .Items.Should().ContainSingle().Which.OwnerId.Should().Be(VendorId);
  }

  [Fact]
  public async Task PublicReadsStayAnonymous()
  {
    (await Caller("anonymous").GetAsync("/api/products")).StatusCode.Should().Be(HttpStatusCode.OK);
    (await Caller("anonymous").GetAsync("/api/categories")).StatusCode.Should().Be(HttpStatusCode.OK);
  }

  // ---- categories stay admin-only ----

  [Theory]
  [InlineData("vendor")]
  [InlineData("customer")]
  public async Task VendorsAndCustomersCannotWriteCategories(string who)
  {
    var client = Caller(who);
    var id = _categoryId;

    (await client.PostAsJsonAsync("/api/categories", new { name = "New" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    (await client.PutAsJsonAsync($"/api/categories/{id}", new { id, name = "Renamed" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    (await client.DeleteAsync($"/api/categories/{id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
  }

  // ---- concurrency on real SQL Server ----

  /// <summary>Right before the save, another connection clears the owner (which also bumps RowVersion).</summary>
  private sealed class ClearOwnerBeforeSave : SaveChangesInterceptor
  {
    private readonly string _connectionString;
    private readonly Guid _productId;
    private bool _done;

    public ClearOwnerBeforeSave(string connectionString, Guid productId)
    {
      _connectionString = connectionString;
      _productId = productId;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
      DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
    {
      if (_done) return result;
      _done = true;
      await using var connection = new SqlConnection(_connectionString);
      await connection.OpenAsync(ct);
      await using var command = connection.CreateCommand();
      command.CommandText = "UPDATE Products SET OwnerId = NULL WHERE Id = @id";
      command.Parameters.AddWithValue("@id", _productId);
      await command.ExecuteNonQueryAsync(ct);
      return result;
    }
  }

  private sealed class NullBus : IEventBus
  {
    public Task PublishAsync<T>(T @event, CancellationToken ct = default) where T : class => Task.CompletedTask;
  }

  private CatalogDbContext ContextWithRace(Guid productId) => new(
    new DbContextOptionsBuilder<CatalogDbContext>()
      .UseSqlServer(_factory.ConnectionString)
      .AddInterceptors(new ClearOwnerBeforeSave(_factory.ConnectionString, productId))
      .Options);

  private static FakeUser Vendor() => new(VendorId, AuthPolicies.VendorRole);

  private sealed class FakeUser : ICurrentUser
  {
    private readonly string _role;
    public FakeUser(Guid id, string role) { UserId = id; _role = role; }
    public Guid UserId { get; }
    public bool IsAdmin => _role == AuthPolicies.AdminRole;
    public bool HasPermission(string permission) => RolePermissions.HasPermission([_role], permission);
  }

  [Fact]
  public async Task AnUpdateRacingAnOwnerChangeIs409AndChangesNothing()
  {
    var id = await SeedAsync(VendorId);
    await using var db = ContextWithRace(id);
    var handler = new UpdateProductCommandHandler(db, new NullBus(), Vendor(), NullLogger<UpdateProductCommandHandler>.Instance);

    await FluentActions.Awaiting(() => handler.Handle(Update(id) with { Price = 75m }, CancellationToken.None))
      .Should().ThrowAsync<ConflictException>();

    using var scope = _factory.Services.CreateScope();
    var saved = await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Products.AsNoTracking().SingleAsync(p => p.Id == id);
    saved.Name.Should().Be("Seeded");
    saved.Price.Amount.Should().Be(50m);
    saved.OwnerId.Should().BeNull();
  }

  [Fact]
  public async Task ADeleteRacingAnOwnerChangeIs409AndDeletesNothing()
  {
    var id = await SeedAsync(VendorId);
    await using var db = ContextWithRace(id);
    var handler = new DeleteProductCommandHandler(db, new NullBus(), Vendor(), NullLogger<DeleteProductCommandHandler>.Instance);

    await FluentActions.Awaiting(() => handler.Handle(new DeleteProductCommand(id), CancellationToken.None))
      .Should().ThrowAsync<ConflictException>();

    using var scope = _factory.Services.CreateScope();
    (await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Products.CountAsync(p => p.Id == id)).Should().Be(1);
  }

  // ---- migration ----

  [Fact]
  public async Task TheMigrationKeepsExistingRowsWithANullOwner()
  {
    const string previous = "20261210073853_AddSalePriceAndProductImages";
    var builder = new SqlConnectionStringBuilder(_factory.ConnectionString) { InitialCatalog = "OwnerMigrationTest" };
    await using (var master = new SqlConnection(_factory.ConnectionString))
    {
      await master.OpenAsync();
      await using var create = master.CreateCommand();
      create.CommandText = "IF DB_ID('OwnerMigrationTest') IS NOT NULL DROP DATABASE OwnerMigrationTest; CREATE DATABASE OwnerMigrationTest;";
      await create.ExecuteNonQueryAsync();
    }

    var options = new DbContextOptionsBuilder<CatalogDbContext>().UseSqlServer(builder.ConnectionString).Options;
    await using var db = new CatalogDbContext(options);
    var migrator = db.GetService<IMigrator>();
    await migrator.MigrateAsync(previous);

    var categoryId = Guid.NewGuid();
    var productId = Guid.NewGuid();
    await db.Database.ExecuteSqlInterpolatedAsync($@"
      INSERT INTO Categories (Id, Name, CreatedAt) VALUES ({categoryId}, 'Old', SYSUTCDATETIME());
      INSERT INTO Products (Id, Name, Description, Price, Currency, StockQuantity, CategoryId, CreatedAt)
      VALUES ({productId}, 'Existing', 'D', 10, 'USD', 1, {categoryId}, SYSUTCDATETIME());");

    await migrator.MigrateAsync();

    var owner = await db.Products.Where(p => p.Id == productId).Select(p => new { p.Name, p.OwnerId }).SingleAsync();
    owner.Name.Should().Be("Existing");
    owner.OwnerId.Should().BeNull();
    (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
  }
}
