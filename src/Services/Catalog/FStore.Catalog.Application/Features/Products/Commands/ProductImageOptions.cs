using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Catalog.Application.Features.Products.Commands;

/// <summary>
/// Hosts product images may come from (<c>ProductImages:AllowedOrigins</c>): origins (<c>scheme://host[:port]</c>)
/// separated by spaces or commas. Empty means any host.
/// </summary>
public sealed class ProductImageOptions
{
  public const string SectionName = "ProductImages";

  public string AllowedOrigins { get; set; } = string.Empty;

  /// <summary>The configured origins, normalised (no default port), empty when not restricted.</summary>
  public IReadOnlyList<string> Origins => Parse(AllowedOrigins)
    .Select(e => Uri.TryCreate(e, UriKind.Absolute, out var u) ? u.GetLeftPart(UriPartial.Authority) : e)
    .ToList();

  public bool IsRestricted => Origins.Count > 0;

  public bool IsAllowed(Uri url) =>
    !IsRestricted || Origins.Contains(url.GetLeftPart(UriPartial.Authority), StringComparer.OrdinalIgnoreCase);

  /// <summary>Null when valid, otherwise the problem.</summary>
  public static string? Validate(string? raw)
  {
    foreach (var entry in Parse(raw))
    {
      var ok = Uri.TryCreate(entry, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
               string.IsNullOrEmpty(uri.UserInfo) &&
               uri.Query.Length == 0 && uri.Fragment.Length == 0 &&
               !entry.EndsWith('/') && uri.AbsolutePath == "/";
      if (!ok)
      {
        return $"ProductImages:AllowedOrigins entry '{entry}' must be an origin such as https://images.example.com (http or https, no path).";
      }
    }

    return null;
  }

  private static IEnumerable<string> Parse(string? raw) =>
    (raw ?? string.Empty).Split([' ', ',', ';', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
}

public static class ProductImageOptionsExtensions
{
  /// <summary>Binds <c>ProductImages</c>. A bad origin stops the app at startup.</summary>
  public static IServiceCollection AddProductImageOptions(this IServiceCollection services, IConfiguration config)
  {
    services.AddOptions<ProductImageOptions>()
      .Configure(o => o.AllowedOrigins = config[$"{ProductImageOptions.SectionName}:AllowedOrigins"] ?? string.Empty)
      .Validate(o => ProductImageOptions.Validate(o.AllowedOrigins) is null,
        "ProductImages:AllowedOrigins must list origins such as https://images.example.com separated by spaces or commas (http or https, no path).")
      .ValidateOnStart();
    return services;
  }
}
