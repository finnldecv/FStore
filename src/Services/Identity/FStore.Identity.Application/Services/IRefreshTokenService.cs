namespace FStore.Identity.Application.Services;

public sealed record IssuedRefreshToken(string Token, DateTime ExpiresAt);

public enum RotationStatus
{
  Rotated,
  /// <summary>Unknown or expired token.</summary>
  Invalid,
  /// <summary>The token was already used or revoked. Its whole family has been revoked.</summary>
  Reuse
}

public sealed record RotationResult(RotationStatus Status, string? UserId = null, IssuedRefreshToken? Token = null);

public interface IRefreshTokenService
{
  /// <summary>Starts a new family (a login).</summary>
  Task<IssuedRefreshToken> IssueAsync(string userId, string? ipAddress, CancellationToken cancellationToken);

  /// <summary>Marks the token used and issues its successor in the same family, or detects reuse.</summary>
  Task<RotationResult> RotateAsync(string rawToken, string? ipAddress, CancellationToken cancellationToken);

  /// <summary>Revokes the family the token belongs to. Unknown tokens are ignored.</summary>
  Task RevokeFamilyAsync(string rawToken, CancellationToken cancellationToken);
}
