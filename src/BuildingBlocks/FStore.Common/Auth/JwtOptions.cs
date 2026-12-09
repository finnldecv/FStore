namespace FStore.Common.Auth;

/// <summary>Shared JWT settings, bound from the <c>Jwt</c> configuration section in every service.</summary>
public sealed class JwtOptions
{
  public const string SectionName = "Jwt";

  public string Issuer { get; set; } = string.Empty;

  public string Audience { get; set; } = string.Empty;

  public string SigningKeyBase64 { get; set; } = string.Empty;

  public int AccessTokenMinutes { get; set; } = 15;

  /// <summary>Lifetime of a refresh token (Identity only; other services ignore it).</summary>
  public int RefreshTokenDays { get; set; } = 7;

  /// <summary>Set to false only for local development over plain HTTP. Always true in production.</summary>
  public bool RefreshCookieSecure { get; set; } = true;

  /// <summary>Path the browser scopes the refresh cookie to. It is the path as the browser sees it, i.e. through the gateway.</summary>
  public string RefreshCookiePath { get; set; } = "/identity/api/auth";
}
