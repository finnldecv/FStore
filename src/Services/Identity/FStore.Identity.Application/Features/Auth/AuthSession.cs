namespace FStore.Identity.Application.Features.Auth;

public sealed record AuthUserDto(string Id, string Email, string Name, IReadOnlyList<string> Roles);

/// <summary>What a successful login or refresh produces. The refresh token goes in a cookie, never in the body.</summary>
public sealed record AuthSession(
  string AccessToken,
  DateTime ExpiresAt,
  AuthUserDto User,
  string RefreshToken,
  DateTime RefreshExpiresAt);
