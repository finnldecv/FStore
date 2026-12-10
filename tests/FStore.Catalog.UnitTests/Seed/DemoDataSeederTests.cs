using AwesomeAssertions;
using FStore.Catalog.Application.Features.Products.Commands;
using FStore.Catalog.Domain.Entities;
using FStore.Catalog.Domain.ValueObjects;
using FStore.Catalog.Infrastructure.Data.Seed;
using FStore.Catalog.UnitTests.TestHelpers;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FStore.Catalog.UnitTests.Seed;

public class DemoDataSeederTests
{
  private const string BaseUrl = "http://localhost:5173/images/products";
  private static readonly DemoSeedOptions On = new() { Enabled = true, ImageBaseUrl = BaseUrl };

  private static Task<bool> Seed(FStore.Catalog.Infrastructure.Data.CatalogDbContext db, DemoSeedOptions? o = null) =>
    DemoDataSeeder.SeedAsync(db, o ?? On, NullLogger.Instance);

  [Fact]
  public async Task OptionsAreDisabledByDefault()
  {
    new DemoSeedOptions().Enabled.Should().BeFalse();
    DemoSeedOptions.Validate(new DemoSeedOptions()).Should().BeNull();
    using var db = InMemoryDbContextFactory.Create();
    (await Seed(db, new DemoSeedOptions())).Should().BeFalse();
    (await db.Products.CountAsync()).Should().Be(0);
  }

  [Theory]
  [InlineData("")]
  [InlineData("not a url")]
  [InlineData("/images/products")]
  [InlineData("ftp://x.test/images")]
  [InlineData("http://localhost:5173/images/products/")]
  public void EnabledWithBadImageBaseUrlFailsValidation(string url) =>
    DemoSeedOptions.Validate(new DemoSeedOptions { Enabled = true, ImageBaseUrl = url }).Should().NotBeNull();

  [Fact]
  public void EnabledWithValidImageBaseUrlPasses() => DemoSeedOptions.Validate(On).Should().BeNull();

  [Fact]
  public async Task SeedsFourCategoriesAndTwentyProducts()
  {
    using var db = InMemoryDbContextFactory.Create();
    (await Seed(db)).Should().BeTrue();

    (await db.Categories.CountAsync()).Should().Be(4);
    (await db.Products.CountAsync()).Should().Be(20);
    (await db.Products.Where(p => p.Category == null).CountAsync()).Should().Be(0);
  }

  [Fact]
  public async Task CoversEveryUiState()
  {
    using var db = InMemoryDbContextFactory.Create();
    await Seed(db);
    var products = await db.Products.ToListAsync();

    products.Single(p => p.Name == "Foam Roller").ImageUrl.Should().BeNull();
    products.Count(p => p.ImageUrl is null).Should().Be(1);
    products.Single(p => p.StockQuantity == 0).Name.Should().Be("Studio Sandal");
    products.Single(p => p.StockQuantity == 3).Name.Should().Be("Leather Belt");
    products.Single(p => p.Price.Amount > 10_000m).Name.Should().Be("Pro Squat Rack");
    products.Single(p => p.Name == "Trail Runner").ImageUrl.Should().Be($"{BaseUrl}/trail-runner.svg");
  }

  [Fact]
  public async Task EverySeededImageUrlPassesTheImageRules()
  {
    using var db = InMemoryDbContextFactory.Create();
    await Seed(db);
    var validator = new InlineValidator<string?>();
    validator.RuleFor(x => x).MustBeValidImageUrl(new ProductImageOptions { AllowedOrigins = "http://localhost:5173" });

    foreach (var url in await db.Products.Where(p => p.ImageUrl != null).Select(p => p.ImageUrl).ToListAsync())
    {
      validator.Validate(url).IsValid.Should().BeTrue(url);
    }
  }

  [Fact]
  public async Task RunningTwiceKeepsTwentyProducts()
  {
    using var db = InMemoryDbContextFactory.Create();
    (await Seed(db)).Should().BeTrue();
    (await Seed(db)).Should().BeFalse();
    (await db.Products.CountAsync()).Should().Be(20);
    (await db.Categories.CountAsync()).Should().Be(4);
  }

  [Fact]
  public async Task SeedsNothingWhenAProductExists()
  {
    using var db = InMemoryDbContextFactory.Create();
    db.Products.Add(new Product { Name = "Mine", Price = Money.Usd(1), CategoryId = Guid.NewGuid() });
    await db.SaveChangesAsync();

    (await Seed(db)).Should().BeFalse();
    (await db.Products.CountAsync()).Should().Be(1);
    (await db.Categories.CountAsync()).Should().Be(0);
  }

  [Fact]
  public async Task SeedsNothingWhenACategoryExists()
  {
    using var db = InMemoryDbContextFactory.Create();
    db.Categories.Add(new Category("Mine"));
    await db.SaveChangesAsync();

    (await Seed(db)).Should().BeFalse();
    (await db.Products.CountAsync()).Should().Be(0);
    (await db.Categories.CountAsync()).Should().Be(1);
  }

  [Fact]
  public void EnabledInProductionThrowsAClearError()
  {
    var act = () => DemoDataSeeder.EnsureAllowed(On, isProduction: true);
    act.Should().Throw<InvalidOperationException>().WithMessage("*Seed:DemoData:Enabled*Production*");
  }

  [Fact]
  public void DisabledInProductionAndEnabledElsewhereAreFine()
  {
    DemoDataSeeder.EnsureAllowed(new DemoSeedOptions(), isProduction: true);
    DemoDataSeeder.EnsureAllowed(On, isProduction: false);
  }
}
