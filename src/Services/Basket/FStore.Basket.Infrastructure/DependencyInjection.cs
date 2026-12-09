using FStore.Basket.Infrastructure.Catalog;
using FStore.Basket.Infrastructure.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace FStore.Basket.Infrastructure;

public static class DependencyInjection
{
  public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
  {
    services.AddSingleton<IConnectionMultiplexer>(sp =>
    {
      var isDocker = Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true";

      var connectionString = isDocker
          ? "basketdb:6379"
          : configuration.GetConnectionString("BasketDb") ?? "localhost:6379";
      var options = ConfigurationOptions.Parse(connectionString);
      options.AbortOnConnectFail = false;

      return ConnectionMultiplexer.Connect(options);
    });

    services.AddScoped<IBasketRepository, RedisBasketRepository>();

    var catalogBaseUrl = configuration["Services:Catalog:BaseUrl"];
    if (string.IsNullOrWhiteSpace(catalogBaseUrl) || !Uri.TryCreate(catalogBaseUrl, UriKind.Absolute, out var catalogUri))
      throw new InvalidOperationException("Services:Catalog:BaseUrl is required and must be an absolute URL.");

    // Short timeout and no retry here: a slow Catalog must fail fast (the retry policy comes in Phase 3).
    services.AddHttpClient<ICatalogClient, CatalogClient>(client =>
    {
      client.BaseAddress = catalogUri;
      client.Timeout = TimeSpan.FromSeconds(3);
    });

    return services;
  }
}