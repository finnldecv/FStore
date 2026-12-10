using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Catalog.Infrastructure.Data.Seed;

/// <summary>Demo catalogue seed (<c>Seed:DemoData</c>). Off by default, and refused in Production.</summary>
public sealed class DemoSeedOptions
{
  public const string SectionName = "Seed:DemoData";

  public bool Enabled { get; set; }

  /// <summary>Where the seeded product images are served from, without a trailing slash.</summary>
  public string ImageBaseUrl { get; set; } = string.Empty;

  /// <summary>Null when valid. <see cref="ImageBaseUrl"/> only matters while the seed is enabled.</summary>
  public static string? Validate(DemoSeedOptions o)
  {
    if (!o.Enabled)
    {
      return null;
    }

    var ok = Uri.TryCreate(o.ImageBaseUrl, UriKind.Absolute, out var uri) &&
             (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
             !o.ImageBaseUrl.EndsWith('/');
    return ok ? null : "Seed:DemoData:ImageBaseUrl must be an absolute http or https URL without a trailing slash.";
  }
}

public static class DemoSeedOptionsExtensions
{
  public static IServiceCollection AddDemoSeedOptions(this IServiceCollection services, IConfiguration config)
  {
    services.AddOptions<DemoSeedOptions>()
      .Configure(o =>
      {
        // Read by hand: Bind needs a package this project does not reference.
        o.Enabled = bool.TryParse(config[$"{DemoSeedOptions.SectionName}:Enabled"], out var enabled) && enabled;
        o.ImageBaseUrl = config[$"{DemoSeedOptions.SectionName}:ImageBaseUrl"] ?? string.Empty;
      })
      .Validate(o => DemoSeedOptions.Validate(o) is null,
        "Seed:DemoData:ImageBaseUrl must be an absolute http or https URL without a trailing slash.")
      .ValidateOnStart();
    return services;
  }
}
