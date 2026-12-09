using FStore.Common.Health;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace FStore.Basket.Api;

public sealed class RedisHealthCheck : IHealthCheck
{
  private readonly IConnectionMultiplexer _redis;

  public RedisHealthCheck(IConnectionMultiplexer redis) => _redis = redis;

  public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
  {
    try
    {
      var latency = await _redis.GetDatabase().PingAsync();
      return HealthCheckResult.Healthy($"Redis answered in {latency.TotalMilliseconds:0} ms");
    }
    catch (Exception ex)
    {
      return HealthCheckResult.Unhealthy("Redis is unreachable", ex);
    }
  }
}

public static class RedisHealthExtensions
{
  public static IHealthChecksBuilder AddFStoreRedisCheck(this IHealthChecksBuilder builder) =>
    builder.AddCheck<RedisHealthCheck>("redis", tags: new[] { HealthExtensions.ReadyTag });
}
