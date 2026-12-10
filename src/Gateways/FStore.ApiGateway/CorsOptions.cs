namespace FStore.ApiGateway;

/// <summary>
/// Browser origins allowed to call the gateway. Section <c>Cors</c>. One string, split on commas and spaces, so a single
/// environment variable (<c>CORS_ALLOWED_ORIGINS</c>) carries the list.
/// </summary>
public sealed class CorsOptions
{
  public const string SectionName = "Cors";

  public string AllowedOrigins { get; set; } = string.Empty;

  public string[] Origins => Split(AllowedOrigins);

  public static string[] Split(string? value) =>
    (value ?? string.Empty)
      .Split([',', ' ', ';', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

  /// <summary>An absolute http(s) origin: scheme, host and optional port. No path, query, fragment, user info or wildcard.</summary>
  public static bool IsValidOrigin(string origin)
  {
    if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
    if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
    if (string.IsNullOrEmpty(uri.Host) || origin.Contains('*')) return false;

    var afterScheme = origin[(origin.IndexOf("://", StringComparison.Ordinal) + 3)..];
    return afterScheme.Length > 0 && afterScheme.IndexOfAny(['/', '?', '#', '@', '\\']) < 0;
  }

  /// <summary>Returns an error message, or null when the list is acceptable.</summary>
  public static string? Validate(CorsOptions options, bool emptyIsAllowed)
  {
    var origins = options.Origins;

    if (origins.Length == 0)
      return emptyIsAllowed
        ? null
        : "Cors:AllowedOrigins is empty. Set CORS_ALLOWED_ORIGINS to the web app origin(s), for example https://app.example.com.";

    var bad = origins.FirstOrDefault(o => !IsValidOrigin(o));
    return bad is null
      ? null
      : $"Cors:AllowedOrigins entry '{bad}' is not valid. Use absolute http(s) origins with no path or trailing slash, separated by commas.";
  }
}
