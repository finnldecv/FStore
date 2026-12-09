using FStore.Basket.Infrastructure.Catalog;
using FStore.Basket.IntegrationTests.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace FStore.Basket.IntegrationTests.Fixtures;

public class BasketApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
  private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine").Build();

  public FakeCatalogClient Catalog { get; } = new();

  public async Task InitializeAsync()
  {
    await _redis.StartAsync();
  }

  async Task IAsyncLifetime.DisposeAsync()
  {
    await _redis.DisposeAsync();
    await base.DisposeAsync();
  }

  /// <summary>An HTTP client that sends a real, signed bearer token for <paramref name="userId"/>.</summary>
  public HttpClient CreateClientFor(Guid userId, params string[] roles)
  {
    var client = CreateClient();
    client.DefaultRequestHeaders.Authorization =
      new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", TestTokens.Create(userId, roles));
    return client;
  }

  protected override void ConfigureWebHost(IWebHostBuilder builder)
  {
    builder.UseEnvironment("Testing");

    builder.ConfigureAppConfiguration((_, config) =>
    {
      config.AddInMemoryCollection(new Dictionary<string, string?>
      {
        ["Jwt:SigningKeyBase64"] = TestTokens.SigningKeyBase64,
        ["Jwt:Issuer"] = TestTokens.Issuer,
        ["Jwt:Audience"] = TestTokens.Audience
      });
    });

    builder.ConfigureLogging(logging =>
    {
      logging.ClearProviders();
      logging.AddConsole();
      logging.SetMinimumLevel(LogLevel.Warning);
    });
    builder.ConfigureServices(services =>
    {
      var descriptor = services.SingleOrDefault(
        d => d.ServiceType == typeof(IConnectionMultiplexer)
      );
      if (descriptor != null) services.Remove(descriptor);

      services.AddSingleton<IConnectionMultiplexer>(
        ConnectionMultiplexer.Connect(_redis.GetConnectionString())
      );

      services.RemoveAll<ICatalogClient>();
      services.AddSingleton<ICatalogClient>(Catalog);
    });
  }
}
