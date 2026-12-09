using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FStore.Common.Database;

/// <summary>Startup database behaviour, from the <c>Database</c> section.</summary>
public sealed class DatabaseOptions
{
  public const string SectionName = "Database";

  /// <summary>Apply pending EF migrations when the service starts. Production can turn it off once another step migrates.</summary>
  public bool MigrateOnStartup { get; set; } = true;
}

public static class DatabaseExtensions
{
  /// <summary>Binds <c>Database:MigrateOnStartup</c> (default true). A value that is not a boolean stops the app at startup.</summary>
  public static IServiceCollection AddFStoreDatabaseOptions(this IServiceCollection services, IConfiguration config)
  {
    var key = $"{DatabaseOptions.SectionName}:{nameof(DatabaseOptions.MigrateOnStartup)}";

    // Parsed by hand: a missing, null or empty value means the default (true), anything else must be a boolean.
    services.AddOptions<DatabaseOptions>()
      .Configure(o =>
      {
        var raw = config[key];
        o.MigrateOnStartup = !bool.TryParse(raw, out var flag) || flag;
      })
      .Validate(_ => IsValidFlag(config[key]), "Database:MigrateOnStartup must be 'true' or 'false'.")
      .ValidateOnStart();
    return services;
  }

  public static bool IsValidFlag(string? raw) => string.IsNullOrWhiteSpace(raw) || bool.TryParse(raw, out _);

  /// <summary>Runs <c>Migrate()</c> for <typeparamref name="TDbContext"/> unless <c>Database:MigrateOnStartup</c> is false.</summary>
  public static async Task MigrateIfEnabledAsync<TDbContext>(this WebApplication app) where TDbContext : DbContext
  {
    var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("FStore.Database");
    if (!app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.MigrateOnStartup)
    {
      logger.LogInformation("Database:MigrateOnStartup is false; not migrating {Context}", typeof(TDbContext).Name);
      return;
    }

    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<TDbContext>().Database.MigrateAsync();
  }
}
