using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FStore.Common.Health;

public static class HealthExtensions
{
  /// <summary>Tag of the checks that decide readiness (dependencies). MassTransit tags its bus check the same way.</summary>
  public const string ReadyTag = "ready";

  /// <summary>Registers health checks. Add dependency checks with the <see cref="ReadyTag"/> tag.</summary>
  public static IHealthChecksBuilder AddFStoreHealthChecks(this IServiceCollection services) =>
    services.AddHealthChecks();

  /// <summary>SQL Server (or any relational) check for <typeparamref name="TDbContext"/>, part of readiness.</summary>
  public static IHealthChecksBuilder AddFStoreDbCheck<TDbContext>(this IHealthChecksBuilder builder)
    where TDbContext : Microsoft.EntityFrameworkCore.DbContext =>
    builder.AddDbContextCheck<TDbContext>(name: "database", tags: new[] { ReadyTag });

  /// <summary>
  /// <c>/health/live</c>: the process answers, no dependencies are checked.
  /// <c>/health/ready</c>: every check tagged <see cref="ReadyTag"/> passes.
  /// Both are anonymous, and are not routed through the gateway.
  /// </summary>
  public static IEndpointRouteBuilder MapFStoreHealth(this IEndpointRouteBuilder endpoints)
  {
    endpoints.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false })
      .AllowAnonymous();
    endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
      Predicate = check => check.Tags.Contains(ReadyTag),
      // MassTransit reports a lost broker connection as Degraded; a degraded dependency means not ready.
      ResultStatusCodes =
      {
        [HealthStatus.Healthy] = StatusCodes.Status200OK,
        [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
        [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
      }
    }).AllowAnonymous();
    return endpoints;
  }
}
