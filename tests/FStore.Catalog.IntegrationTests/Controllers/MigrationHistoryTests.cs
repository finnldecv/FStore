using AwesomeAssertions;
using FStore.Catalog.Infrastructure.Data;
using FStore.Catalog.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Catalog.IntegrationTests.Controllers;

public class MigrationHistoryTests : IClassFixture<CatalogApiFactory>
{
  private readonly CatalogApiFactory _factory;

  public MigrationHistoryTests(CatalogApiFactory factory) => _factory = factory;

  [Fact]
  public async Task ResetBetweenTests_KeepsMigrationHistory()
  {
    await _factory.ResetDatabaseAsync();

    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();

    (await db.Database.GetAppliedMigrationsAsync()).Should().NotBeEmpty();
    (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
  }
}
