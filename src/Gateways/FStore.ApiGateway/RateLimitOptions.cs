namespace FStore.ApiGateway;

/// <summary>Per-client-IP request limits, in requests per minute. Section <c>RateLimiting</c>.</summary>
public sealed class RateLimitOptions
{
  public const string SectionName = "RateLimiting";

  /// <summary>Login and register, each counted separately.</summary>
  public int AuthPerMinute { get; set; } = 10;

  public int RefreshPerMinute { get; set; } = 30;

  /// <summary>Everything else.</summary>
  public int GlobalPerMinute { get; set; } = 300;
}

/// <summary>Proxies whose X-Forwarded-For is trusted. Section <c>ForwardedHeaders</c>. Empty means the header is ignored.</summary>
public sealed class ForwardedHeadersSettings
{
  public const string SectionName = "ForwardedHeaders";

  /// <summary>Single addresses, e.g. 10.0.0.5.</summary>
  public string[] KnownProxies { get; set; } = [];

  /// <summary>CIDR ranges, e.g. 172.16.0.0/12.</summary>
  public string[] KnownNetworks { get; set; } = [];
}
