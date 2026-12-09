using AwesomeAssertions;
using FStore.Catalog.Application.Features.Products.Commands.CreateProduct;
using FStore.Catalog.Application.Features.Products.Commands.UpdateProduct;
using FStore.Catalog.Domain.Entities;
using FStore.Catalog.Domain.ValueObjects;
using FStore.Catalog.UnitTests.TestHelpers;
using FStore.EventBus;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace FStore.Catalog.UnitTests.Features.Products;

public class ImageUrlTests
{
  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("https://cdn.example.com/a.png")]
  [InlineData("http://example.com/a.png")]
  public void CreateValidatorAcceptsEmptyOrHttpUrl(string? url)
  {
    var cmd = new CreateProductCommand("N", "D", 1m, 1, Guid.NewGuid(), url);
    new CreateProductValidator().Validate(cmd).IsValid.Should().BeTrue();
  }

  [Theory]
  [InlineData("javascript:alert(1)")]
  [InlineData("data:image/png;base64,AAAA")]
  [InlineData("/images/a.png")]
  [InlineData("ftp://example.com/a.png")]
  public void CreateValidatorRejectsBadScheme(string url)
  {
    var cmd = new CreateProductCommand("N", "D", 1m, 1, Guid.NewGuid(), url);
    new CreateProductValidator().Validate(cmd).IsValid.Should().BeFalse();
  }

  [Fact]
  public void ValidatorsRejectTooLongUrl()
  {
    var url = "https://example.com/" + new string('a', 2048);
    new CreateProductValidator().Validate(new CreateProductCommand("N", "D", 1m, 1, Guid.NewGuid(), url))
      .IsValid.Should().BeFalse();
    new UpdateProductValidator().Validate(new UpdateProductCommand(Guid.NewGuid(), "N", "D", 1m, 1, Guid.NewGuid(), url))
      .IsValid.Should().BeFalse();
  }

  [Fact]
  public void UpdateValidatorRejectsJavascriptUrl()
  {
    new UpdateProductValidator()
      .Validate(new UpdateProductCommand(Guid.NewGuid(), "N", "D", 1m, 1, Guid.NewGuid(), "javascript:alert(1)"))
      .IsValid.Should().BeFalse();
  }

  [Fact]
  public async Task CreateHandlerStoresAndReturnsImageUrl()
  {
    using var db = InMemoryDbContextFactory.Create();
    var dto = await new CreateProductCommandHandler(db).Handle(
      new CreateProductCommand("N", "D", 1m, 1, Guid.NewGuid(), " https://cdn.example.com/a.png "), CancellationToken.None);

    dto.ImageUrl.Should().Be("https://cdn.example.com/a.png");
    (await db.Products.FirstAsync()).ImageUrl.Should().Be("https://cdn.example.com/a.png");
  }

  [Fact]
  public async Task CreateHandlerStoresNullForEmptyUrl()
  {
    using var db = InMemoryDbContextFactory.Create();
    var dto = await new CreateProductCommandHandler(db).Handle(
      new CreateProductCommand("N", "D", 1m, 1, Guid.NewGuid(), ""), CancellationToken.None);
    dto.ImageUrl.Should().BeNull();
  }

  [Fact]
  public async Task UpdateHandlerSetsAndClearsImageUrl()
  {
    using var db = InMemoryDbContextFactory.Create();
    var product = new Product { Name = "L", Price = Money.Usd(5m), StockQuantity = 1, CategoryId = Guid.NewGuid() };
    db.Products.Add(product);
    await db.SaveChangesAsync();
    var handler = new UpdateProductCommandHandler(db, Substitute.For<IEventBus>());

    await handler.Handle(new UpdateProductCommand(product.Id, "L", "D", 5m, 1, product.CategoryId, "https://x.test/a.png"), CancellationToken.None);
    (await db.Products.AsNoTracking().FirstAsync()).ImageUrl.Should().Be("https://x.test/a.png");

    await handler.Handle(new UpdateProductCommand(product.Id, "L", "D", 5m, 1, product.CategoryId, null), CancellationToken.None);
    (await db.Products.AsNoTracking().FirstAsync()).ImageUrl.Should().BeNull();
  }
}
