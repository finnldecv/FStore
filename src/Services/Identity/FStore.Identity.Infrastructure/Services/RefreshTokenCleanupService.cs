using FStore.Identity.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FStore.Identity.Infrastructure.Services;

/// <summary>Section <c>RefreshTokenCleanup</c>.</summary>
public sealed class RefreshTokenCleanupOptions
{
  public const string SectionName = "RefreshTokenCleanup";

  public bool Enabled { get; set; } = true;

  /// <summary>Minutes between runs. 5 to 1440.</summary>
  public int IntervalMinutes { get; set; } = 60;

  /// <summary>Days an expired row is kept before it is deleted. 0 to 30.</summary>
  public int GraceDays { get; set; } = 1;

  public static bool IsValid(RefreshTokenCleanupOptions o) =>
    o.IntervalMinutes is >= 5 and <= 1440 && o.GraceDays is >= 0 and <= 30;
}

/// <summary>
/// Deletes refresh tokens that expired more than <see cref="RefreshTokenCleanupOptions.GraceDays"/> ago. Only
/// <c>ExpiresAt</c> decides: a revoked or used row stays until it expires, because reuse detection needs it while the
/// token could still be valid. The delete is idempotent, so several Identity instances can run it together.
/// </summary>
public sealed class RefreshTokenCleanupService : BackgroundService
{
  public const int BatchSize = 1000;

  private readonly IServiceScopeFactory _scopes;
  private readonly RefreshTokenCleanupOptions _options;
  private readonly TimeProvider _time;
  private readonly ILogger<RefreshTokenCleanupService> _logger;

  public RefreshTokenCleanupService(
    IServiceScopeFactory scopes,
    IOptions<RefreshTokenCleanupOptions> options,
    TimeProvider time,
    ILogger<RefreshTokenCleanupService> logger)
  {
    _scopes = scopes;
    _options = options.Value;
    _time = time;
    _logger = logger;
  }

  protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
    _options.Enabled
      ? RunLoopAsync(TimeSpan.FromMinutes(_options.IntervalMinutes), stoppingToken)
      : Task.CompletedTask;

  /// <summary>Runs now, then every <paramref name="interval"/>. A failed run is logged and the loop goes on.</summary>
  public async Task RunLoopAsync(TimeSpan interval, CancellationToken ct)
  {
    using var timer = new PeriodicTimer(interval, _time);
    do
    {
      try
      {
        var deleted = await RunOnceAsync(ct);
        if (deleted > 0)
          _logger.LogInformation("Deleted {Count} expired refresh token(s)", deleted);
      }
      catch (OperationCanceledException) when (ct.IsCancellationRequested)
      {
        return;
      }
      catch (Exception ex)
      {
        _logger.LogError(ex, "Refresh token cleanup failed; it will run again in {Interval}", interval);
      }
    }
    while (await WaitAsync(timer, ct));
  }

  private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken ct)
  {
    try { return await timer.WaitForNextTickAsync(ct); }
    catch (OperationCanceledException) { return false; }
  }

  /// <summary>Deletes expired rows in batches and returns how many.</summary>
  public async Task<int> RunOnceAsync(CancellationToken ct)
  {
    var cutoff = _time.GetUtcNow().UtcDateTime.AddDays(-_options.GraceDays);
    var total = 0;

    using var scope = _scopes.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

    while (true)
    {
      var ids = await db.RefreshTokens
        .Where(t => t.ExpiresAt < cutoff)
        .OrderBy(t => t.ExpiresAt)
        .Select(t => t.Id)
        .Take(BatchSize)
        .ToListAsync(ct);

      if (ids.Count == 0) break;

      total += await db.RefreshTokens.Where(t => ids.Contains(t.Id)).ExecuteDeleteAsync(ct);

      if (ids.Count < BatchSize) break;
    }

    return total;
  }
}

public static class RefreshTokenCleanupExtensions
{
  /// <summary>
  /// Registers the cleanup. <c>RefreshTokenCleanup:Enabled</c> defaults to true, and to false in the Testing environment
  /// so integration tests are not affected unless they turn it on.
  /// </summary>
  public static IServiceCollection AddRefreshTokenCleanup(
    this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
  {
    string Key(string name) => $"{RefreshTokenCleanupOptions.SectionName}:{name}";

    services.AddOptions<RefreshTokenCleanupOptions>()
      .Configure(o =>
      {
        o.Enabled = bool.TryParse(configuration[Key(nameof(o.Enabled))], out var enabled)
          ? enabled
          : !environment.IsEnvironment("Testing");
        if (int.TryParse(configuration[Key(nameof(o.IntervalMinutes))], out var interval)) o.IntervalMinutes = interval;
        if (int.TryParse(configuration[Key(nameof(o.GraceDays))], out var grace)) o.GraceDays = grace;
      })
      .Validate(RefreshTokenCleanupOptions.IsValid,
        "RefreshTokenCleanup: IntervalMinutes must be 5 to 1440 and GraceDays 0 to 30.")
      .ValidateOnStart();

    services.TryAddSingleton(TimeProvider.System);
    services.AddHostedService<RefreshTokenCleanupService>();
    return services;
  }
}
