using AwesomeAssertions;
using FStore.Catalog.Domain.Entities;
using FStore.Catalog.IntegrationTests.Fixtures;
using FStore.Catalog.Infrastructure.Data;
using FStore.EventBus.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Catalog.IntegrationTests.Controllers;

public class StockReservationTests : IClassFixture<CatalogApiFactory>, IAsyncLifetime
{
  private readonly CatalogApiFactory _factory;

  public StockReservationTests(CatalogApiFactory factory)
  {
    _factory = factory;
    _ = factory.CreateClient(); // starts the host and the in-memory bus
  }

  public Task InitializeAsync() => _factory.ResetDatabaseAsync();
  public Task DisposeAsync() => Task.CompletedTask;

  [Fact]
  public async Task StockReservationMigrationIsApplied()
  {
    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();

    (await db.StockReservations.CountAsync()).Should().Be(0);

    var rowVersionColumns = await db.Database
      .SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM sys.columns WHERE object_id = OBJECT_ID('Products') AND name = 'RowVersion'")
      .SingleAsync();
    rowVersionColumns.Should().Be(1);

    var uniqueIndexes = await db.Database
      .SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM sys.indexes WHERE object_id = OBJECT_ID('StockReservations') AND is_unique = 1 AND is_primary_key = 0")
      .SingleAsync();
    uniqueIndexes.Should().Be(1);
  }

  [Fact]
  public async Task TwoParallelReservationsOfTheLastUnitEndWithExactlyOneSuccess()
  {
    var productId = await SeedProductAsync(stock: 1);
    var bus = _factory.Services.GetRequiredService<IBus>();

    var orderA = Guid.NewGuid();
    var orderB = Guid.NewGuid();
    await Task.WhenAll(
      bus.Publish(OrderFor(orderA, productId)),
      bus.Publish(OrderFor(orderB, productId)));

    // Wait for one reservation, then give the losing consumer time to retry and fail.
    await WaitUntilAsync(async () => await CountReservationsAsync() >= 1);
    await Task.Delay(TimeSpan.FromSeconds(4));

    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    (await db.StockReservations.CountAsync()).Should().Be(1);
    (await db.Products.AsNoTracking().SingleAsync(p => p.Id == productId)).StockQuantity.Should().Be(0);
  }

  private static OrderCreatedEvent OrderFor(Guid orderId, Guid productId) => new()
  {
    OrderId = orderId,
    UserId = Guid.NewGuid(),
    Items = new List<OrderCreatedItem> { new() { ProductId = productId, Quantity = 1 } }
  };

  private async Task<Guid> SeedProductAsync(int stock)
  {
    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    var category = new Category("Test");
    db.Categories.Add(category);
    var product = new Product { Name = "Last unit", StockQuantity = stock, CategoryId = category.Id };
    db.Products.Add(product);
    await db.SaveChangesAsync();
    return product.Id;
  }

  private async Task<int> CountReservationsAsync()
  {
    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    return await db.StockReservations.CountAsync();
  }

  private static async Task WaitUntilAsync(Func<Task<bool>> condition)
  {
    var deadline = DateTime.UtcNow.AddSeconds(20);
    while (DateTime.UtcNow < deadline)
    {
      if (await condition()) return;
      await Task.Delay(200);
    }
    throw new TimeoutException("Condition was not met in time.");
  }
}
