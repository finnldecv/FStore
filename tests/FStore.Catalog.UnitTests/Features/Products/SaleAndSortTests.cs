using AwesomeAssertions;
using FStore.Catalog.Application.Features.Products.Commands;
using FStore.Catalog.Application.Features.Products.Commands.CreateProduct;
using FStore.Catalog.Application.Features.Products.Commands.UpdateProduct;
using FStore.Catalog.Application.Features.Products.Queries.GetProducts;
using FStore.Catalog.Domain.Entities;
using FStore.Catalog.Domain.ValueObjects;
using FStore.Catalog.Infrastructure.Data;
using FStore.Catalog.UnitTests.TestHelpers;
using FStore.EventBus;
using FStore.EventBus.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FStore.Catalog.UnitTests.Features.Products;

public class SaleAndSortTests
{
  private static readonly IOptions<ProductImageOptions> NoLimit = Options.Create(new ProductImageOptions());
  private static readonly Guid Cat = Guid.NewGuid();

  private static Product P(string name, decimal price, decimal? sale = null, int ageMinutes = 0)
  {
    var p = new Product { Name = name, Price = Money.Usd(price), CategoryId = Cat, StockQuantity = 1 };
    p.CreatedAt = DateTime.UtcNow.AddMinutes(-ageMinutes);
    if (sale is not null) p.SetSalePrice(sale);
    return p;
  }

  private static async Task<List<string>> Names(CatalogDbContext db, ProductSortBy sort, int page = 1, int size = 20)
  {
    var r = await new GetProductsQueryHandler(db).Handle(
      new GetProductsQuery(PageNumber: page, PageSize: size, SortBy: sort), CancellationToken.None);
    return r.Items.Select(i => i.Name).ToList();
  }

  [Fact]
  public async Task EachSortOrdersByTheDocumentedKey()
  {
    using var db = InMemoryDbContextFactory.Create();
    // effective prices: A 50 (sale of 90), B 60, C 10, D 60
    db.Products.AddRange(P("B", 60, ageMinutes: 1), P("A", 90, sale: 50, ageMinutes: 3),
      P("C", 10, ageMinutes: 2), P("D", 60, ageMinutes: 0));
    await db.SaveChangesAsync();

    (await Names(db, ProductSortBy.Name)).Should().Equal("A", "B", "C", "D");
    (await Names(db, ProductSortBy.Newest)).Should().Equal("D", "B", "C", "A");
    (await Names(db, ProductSortBy.PriceAsc)).Take(2).Should().Equal("C", "A");
    (await Names(db, ProductSortBy.PriceDesc)).Skip(2).Should().Equal("A", "C");
    var asc = await Names(db, ProductSortBy.PriceAsc);
    asc.Skip(2).Should().BeEquivalentTo(new[] { "B", "D" });
  }

  [Fact]
  public async Task PagingIsStableWithEqualPrices()
  {
    using var db = InMemoryDbContextFactory.Create();
    for (var i = 0; i < 7; i++) db.Products.Add(P($"P{i}", 20));
    await db.SaveChangesAsync();

    var all = await Names(db, ProductSortBy.PriceAsc, 1, 20);
    var paged = new List<string>();
    for (var page = 1; page <= 3; page++) paged.AddRange(await Names(db, ProductSortBy.PriceAsc, page, 3));

    paged.Should().Equal(all);
    paged.Distinct().Should().HaveCount(7);
  }

  [Fact]
  public void UnknownSortIsInvalid()
  {
    var validator = new GetProductsQueryValidator();
    validator.Validate(new GetProductsQuery(SortBy: (ProductSortBy)99)).IsValid.Should().BeFalse();
    validator.Validate(new GetProductsQuery(SortBy: ProductSortBy.PriceDesc)).IsValid.Should().BeTrue();
  }

  [Fact]
  public async Task CreatePersistsSaleAndImagesAndTheDtoListsThePrimaryFirst()
  {
    using var db = InMemoryDbContextFactory.Create();
    var cmd = new CreateProductCommand("N", "D", 100m, 3, Cat, "https://i/0.png", 80m,
      new[] { " https://i/1.png ", "", "https://i/2.png" });

    var dto = await new CreateProductCommandHandler(db).Handle(cmd, CancellationToken.None);

    dto.SalePrice.Should().Be(80m);
    dto.ImageUrls.Should().Equal("https://i/0.png", "https://i/1.png", "https://i/2.png");
    var saved = await db.Products.Include(p => p.AdditionalImages).SingleAsync();
    saved.SalePrice.Should().Be(80m);
    saved.AdditionalImages.Should().HaveCount(2);
  }

  [Fact]
  public async Task UpdateReplacesImagesAndClearsTheSaleWhenNull()
  {
    using var db = InMemoryDbContextFactory.Create();
    var product = P("N", 100, sale: 80);
    product.SetAdditionalImages(new[] { "https://i/old.png" });
    db.Products.Add(product);
    await db.SaveChangesAsync();
    var bus = Substitute.For<IEventBus>();

    await new UpdateProductCommandHandler(db, bus).Handle(new UpdateProductCommand(
      product.Id, "N", "D", 100m, 1, Cat, null, null, new[] { "https://i/new.png" }), CancellationToken.None);

    var saved = await db.Products.Include(p => p.AdditionalImages).SingleAsync();
    saved.SalePrice.Should().BeNull();
    saved.AdditionalImages.Should().ContainSingle().Which.Url.Should().Be("https://i/new.png");
    // Sale ended with the regular price unchanged: Basket must still hear about it.
    await bus.Received(1).PublishAsync(
      Arg.Is<ProductPriceChangedEvent>(e => e.NewPrice == 100m && e.SalePrice == null), Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task NoEventWhenNeitherPriceNorSaleChanges()
  {
    using var db = InMemoryDbContextFactory.Create();
    var product = P("N", 100, sale: 80);
    db.Products.Add(product);
    await db.SaveChangesAsync();
    var bus = Substitute.For<IEventBus>();

    await new UpdateProductCommandHandler(db, bus).Handle(new UpdateProductCommand(
      product.Id, "Renamed", "D", 100m, 1, Cat, null, 80m), CancellationToken.None);

    await bus.DidNotReceiveWithAnyArgs().PublishAsync(Arg.Any<object>());
  }

  [Theory]
  [InlineData(80, true)]
  [InlineData(100, false)]
  [InlineData(120, false)]
  [InlineData(0, false)]
  [InlineData(-5, false)]
  public void SalePriceMustBePositiveAndBelowPrice(double sale, bool valid)
  {
    new CreateProductValidator(NoLimit)
      .Validate(new CreateProductCommand("N", "D", 100m, 1, Cat, null, (decimal)sale)).IsValid.Should().Be(valid);
    new UpdateProductValidator(NoLimit)
      .Validate(new UpdateProductCommand(Guid.NewGuid(), "N", "D", 100m, 1, Cat, null, (decimal)sale))
      .IsValid.Should().Be(valid);
  }

  [Fact]
  public void AdditionalImagesAreLimitedAndChecked()
  {
    var v = new CreateProductValidator(Options.Create(new ProductImageOptions { AllowedOrigins = "https://i.test" }));
    var ok = Enumerable.Range(1, 4).Select(i => $"https://i.test/{i}.png").ToList();

    v.Validate(new CreateProductCommand("N", "D", 1m, 1, Cat, null, null, ok)).IsValid.Should().BeTrue();
    v.Validate(new CreateProductCommand("N", "D", 1m, 1, Cat, null, null, ok.Append("https://i.test/5.png").ToList()))
      .IsValid.Should().BeFalse();
    v.Validate(new CreateProductCommand("N", "D", 1m, 1, Cat, null, null, new[] { "javascript:alert(1)" }))
      .IsValid.Should().BeFalse();
    v.Validate(new CreateProductCommand("N", "D", 1m, 1, Cat, null, null, new[] { "https://evil.test/a.png" }))
      .IsValid.Should().BeFalse();
  }
}
