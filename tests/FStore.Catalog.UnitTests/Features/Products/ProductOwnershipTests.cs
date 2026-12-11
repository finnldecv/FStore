using AwesomeAssertions;
using FStore.Catalog.Application.Features.Products;
using FStore.Catalog.Application.Features.Products.Commands.AssignProductOwner;
using FStore.Catalog.Application.Features.Products.Commands.CreateProduct;
using FStore.Catalog.Application.Features.Products.Commands.DeleteProduct;
using FStore.Catalog.Application.Features.Products.Commands.UpdateProduct;
using FStore.Catalog.Application.Features.Products.Queries.GetMyProducts;
using FStore.Catalog.Application.Features.Categories.Queries.GetCategoryById;
using FStore.Catalog.Domain.Entities;
using FStore.Catalog.Domain.ValueObjects;
using FStore.Catalog.UnitTests.TestHelpers;
using FStore.Common.Auth;
using FStore.Common.Exceptions;
using FStore.EventBus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FStore.Catalog.UnitTests.Features.Products;

public class ProductOwnershipTests
{
  private static Product NewProduct(Guid? owner, string name = "Laptop")
  {
    var p = new Product
    {
      Name = name, Description = "X", Price = Money.Usd(100m), StockQuantity = 3, CategoryId = Guid.NewGuid()
    };
    p.AssignOwner(owner);
    return p;
  }

  private static UpdateProductCommand UpdateOf(Product p, string name = "Renamed") =>
    new(p.Id, name, "X", 100m, 3, p.CategoryId);

  private static UpdateProductCommandHandler UpdateHandler(Catalog.Infrastructure.Data.CatalogDbContext db, ICurrentUser user) =>
    new(db, Substitute.For<IEventBus>(), user, NullLogger<UpdateProductCommandHandler>.Instance);

  private static DeleteProductCommandHandler DeleteHandler(Catalog.Infrastructure.Data.CatalogDbContext db, ICurrentUser user) =>
    new(db, Substitute.For<IEventBus>(), user, NullLogger<DeleteProductCommandHandler>.Instance);

  // ---- the own-or-any helper ----

  [Fact]
  public void AdminMayEditAndDeleteEveryProduct()
  {
    var admin = FakeCurrentUser.Admin();
    foreach (var product in new[] { NewProduct(null), NewProduct(Guid.NewGuid()), NewProduct(admin.UserId) })
    {
      ProductAccess.CanEdit(product, admin).Should().BeTrue();
      ProductAccess.CanDelete(product, admin).Should().BeTrue();
    }
  }

  [Fact]
  public void VendorMayChangeOnlyTheirOwnProducts()
  {
    var vendor = FakeCurrentUser.Vendor();

    ProductAccess.CanEdit(NewProduct(vendor.UserId), vendor).Should().BeTrue();
    ProductAccess.CanDelete(NewProduct(vendor.UserId), vendor).Should().BeTrue();
    ProductAccess.CanEdit(NewProduct(Guid.NewGuid()), vendor).Should().BeFalse();
    ProductAccess.CanDelete(NewProduct(Guid.NewGuid()), vendor).Should().BeFalse();
    ProductAccess.CanEdit(NewProduct(null), vendor).Should().BeFalse();
    ProductAccess.CanDelete(NewProduct(null), vendor).Should().BeFalse();
  }

  [Fact]
  public void CustomerMayChangeNothing_EvenWhenTheyAreTheStoredOwner()
  {
    // A demoted vendor keeps ownership but loses the .own permissions (open question 3).
    var customer = FakeCurrentUser.Customer();

    ProductAccess.CanEdit(NewProduct(customer.UserId), customer).Should().BeFalse();
    ProductAccess.CanDelete(NewProduct(customer.UserId), customer).Should().BeFalse();
    ProductAccess.CanEdit(NewProduct(null), customer).Should().BeFalse();
  }

  // ---- create ----

  [Fact]
  public async Task CreateSetsTheOwnerFromTheToken()
  {
    using var db = InMemoryDbContextFactory.Create();
    var vendor = FakeCurrentUser.Vendor();

    var dto = await new CreateProductCommandHandler(db, vendor).Handle(
      new CreateProductCommand("Mat", "Yoga", 20m, 5, Guid.NewGuid()), CancellationToken.None);

    dto.OwnerId.Should().Be(vendor.UserId);
    (await db.Products.SingleAsync()).OwnerId.Should().Be(vendor.UserId);
  }

  [Fact]
  public void CreateCommandHasNoOwnerField_SoAClientCannotChooseOne()
  {
    typeof(CreateProductCommand).GetProperties().Select(p => p.Name).Should().NotContain(n => n.Contains("Owner"));
    typeof(UpdateProductCommand).GetProperties().Select(p => p.Name).Should().NotContain(n => n.Contains("Owner"));
  }

  // ---- update and delete ----

  [Fact]
  public async Task UpdateByTheOwnerSucceedsAndKeepsTheOwner()
  {
    using var db = InMemoryDbContextFactory.Create();
    var vendor = FakeCurrentUser.Vendor();
    var product = NewProduct(vendor.UserId);
    db.Products.Add(product);
    await db.SaveChangesAsync();

    (await UpdateHandler(db, vendor).Handle(UpdateOf(product), CancellationToken.None)).Should().BeTrue();

    db.ChangeTracker.Clear();
    var saved = await db.Products.SingleAsync();
    saved.Name.Should().Be("Renamed");
    saved.OwnerId.Should().Be(vendor.UserId);
  }

  [Theory]
  [InlineData("other")]
  [InlineData("unowned")]
  public async Task UpdateAndDeleteByAVendorOnSomeoneElsesOrAnUnownedProductAreForbidden(string kind)
  {
    using var db = InMemoryDbContextFactory.Create();
    var vendor = FakeCurrentUser.Vendor();
    var product = NewProduct(kind == "other" ? Guid.NewGuid() : null);
    db.Products.Add(product);
    await db.SaveChangesAsync();

    await FluentActions.Awaiting(() => UpdateHandler(db, vendor).Handle(UpdateOf(product), CancellationToken.None))
      .Should().ThrowAsync<ForbiddenException>();
    await FluentActions.Awaiting(() => DeleteHandler(db, vendor).Handle(new DeleteProductCommand(product.Id), CancellationToken.None))
      .Should().ThrowAsync<ForbiddenException>();

    db.ChangeTracker.Clear();
    (await db.Products.SingleAsync()).Name.Should().Be("Laptop");
  }

  [Fact]
  public async Task CustomerIsForbiddenAndAMissingProductIsStillNotFound()
  {
    using var db = InMemoryDbContextFactory.Create();
    var customer = FakeCurrentUser.Customer();
    var product = NewProduct(null);
    db.Products.Add(product);
    await db.SaveChangesAsync();

    await FluentActions.Awaiting(() => DeleteHandler(db, customer).Handle(new DeleteProductCommand(product.Id), CancellationToken.None))
      .Should().ThrowAsync<ForbiddenException>();
    (await DeleteHandler(db, customer).Handle(new DeleteProductCommand(Guid.NewGuid()), CancellationToken.None))
      .Should().BeFalse();
  }

  [Fact]
  public async Task DeleteByTheOwnerAndByAnAdminSucceed()
  {
    using var db = InMemoryDbContextFactory.Create();
    var vendor = FakeCurrentUser.Vendor();
    var mine = NewProduct(vendor.UserId, "Mine");
    var other = NewProduct(Guid.NewGuid(), "Other");
    db.Products.AddRange(mine, other);
    await db.SaveChangesAsync();

    (await DeleteHandler(db, vendor).Handle(new DeleteProductCommand(mine.Id), CancellationToken.None)).Should().BeTrue();
    (await DeleteHandler(db, FakeCurrentUser.Admin()).Handle(new DeleteProductCommand(other.Id), CancellationToken.None)).Should().BeTrue();

    (await db.Products.CountAsync()).Should().Be(0);
  }

  // ---- mine ----

  [Fact]
  public async Task MineReturnsOnlyTheCallersProductsNewestFirstAndPages()
  {
    using var db = InMemoryDbContextFactory.Create();
    var vendor = FakeCurrentUser.Vendor();
    for (var i = 0; i < 5; i++)
    {
      var p = NewProduct(vendor.UserId, $"P{i}");
      p.CreatedAt = new DateTime(2026, 1, 1 + i, 0, 0, 0, DateTimeKind.Utc);
      db.Products.Add(p);
    }
    db.Products.Add(NewProduct(Guid.NewGuid(), "Foreign"));
    db.Products.Add(NewProduct(null, "Unowned"));
    await db.SaveChangesAsync();

    var handler = new GetMyProductsQueryHandler(db, vendor);
    var first = await handler.Handle(new GetMyProductsQuery(1, 2), CancellationToken.None);
    var last = await handler.Handle(new GetMyProductsQuery(3, 2), CancellationToken.None);

    first.TotalCount.Should().Be(5);
    first.Items.Select(i => i.Name).Should().Equal("P4", "P3");
    last.Items.Select(i => i.Name).Should().Equal("P0");
    first.Items.Should().OnlyContain(i => i.OwnerId == vendor.UserId);
  }

  [Fact]
  public async Task MineCapsThePageSizeAtFifty()
  {
    using var db = InMemoryDbContextFactory.Create();
    var result = await new GetMyProductsQueryHandler(db, FakeCurrentUser.Vendor())
      .Handle(new GetMyProductsQuery(1, 500), CancellationToken.None);

    result.PageSize.Should().Be(50);
  }

  // ---- assign owner ----

  [Fact]
  public async Task AdminSetsAndClearsTheOwner()
  {
    using var db = InMemoryDbContextFactory.Create();
    var product = NewProduct(null);
    db.Products.Add(product);
    await db.SaveChangesAsync();
    var vendorId = Guid.NewGuid();
    var handler = new AssignProductOwnerCommandHandler(db, FakeCurrentUser.Admin(), NullLogger<AssignProductOwnerCommandHandler>.Instance);

    (await handler.Handle(new AssignProductOwnerCommand(product.Id, vendorId), CancellationToken.None)).Should().BeTrue();
    db.ChangeTracker.Clear();
    (await db.Products.SingleAsync()).OwnerId.Should().Be(vendorId);

    (await handler.Handle(new AssignProductOwnerCommand(product.Id, null), CancellationToken.None)).Should().BeTrue();
    db.ChangeTracker.Clear();
    (await db.Products.SingleAsync()).OwnerId.Should().BeNull();
  }

  [Fact]
  public async Task AssignOwnerIsNotFoundForAMissingProductAndForbiddenForNonAdmins()
  {
    using var db = InMemoryDbContextFactory.Create();
    var product = NewProduct(null);
    db.Products.Add(product);
    await db.SaveChangesAsync();

    var admin = new AssignProductOwnerCommandHandler(db, FakeCurrentUser.Admin(), NullLogger<AssignProductOwnerCommandHandler>.Instance);
    (await admin.Handle(new AssignProductOwnerCommand(Guid.NewGuid(), Guid.NewGuid()), CancellationToken.None)).Should().BeFalse();

    foreach (var caller in new ICurrentUser[] { FakeCurrentUser.Vendor(), FakeCurrentUser.Customer() })
    {
      var handler = new AssignProductOwnerCommandHandler(db, caller, NullLogger<AssignProductOwnerCommandHandler>.Instance);
      await FluentActions.Awaiting(() => handler.Handle(new AssignProductOwnerCommand(product.Id, caller.UserId), CancellationToken.None))
        .Should().ThrowAsync<ForbiddenException>();
    }
  }

  [Fact]
  public async Task AssignOwnerRejectsAnEmptyGuid()
  {
    using var db = InMemoryDbContextFactory.Create();
    var handler = new AssignProductOwnerCommandHandler(db, FakeCurrentUser.Admin(), NullLogger<AssignProductOwnerCommandHandler>.Instance);

    await FluentActions.Awaiting(() => handler.Handle(new AssignProductOwnerCommand(Guid.NewGuid(), Guid.Empty), CancellationToken.None))
      .Should().ThrowAsync<AppException>();
  }

  // ---- the owner id is private ----

  [Fact]
  public async Task TheOwnerIdIsOnlyReturnedWhenAsked()
  {
    using var db = InMemoryDbContextFactory.Create();
    var product = NewProduct(Guid.NewGuid());
    db.Products.Add(product);
    await db.SaveChangesAsync();
    var handler = new GetProductByIdQueryHandler(db);

    (await handler.Handle(new GetProductByIdQuery(product.Id), CancellationToken.None))!.OwnerId.Should().BeNull();
    (await handler.Handle(new GetProductByIdQuery(product.Id, IncludeOwner: true), CancellationToken.None))!
      .OwnerId.Should().Be(product.OwnerId);
  }
}
