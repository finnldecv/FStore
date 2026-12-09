namespace FStore.Identity.Domain.Entities;

/// <summary>
/// One link in a refresh-token chain. Only the SHA-256 hash of the raw token is stored.
/// Tokens that descend from the same login share a <see cref="FamilyId"/>, so reuse of an old token can revoke the whole chain.
/// </summary>
public class RefreshToken
{
  public Guid Id { get; set; }
  public string UserId { get; set; } = string.Empty;
  public string TokenHash { get; set; } = string.Empty;
  public Guid FamilyId { get; set; }
  public DateTime ExpiresAt { get; set; }
  public DateTime CreatedAt { get; set; }
  public string? CreatedByIp { get; set; }
  public DateTime? UsedAt { get; set; }
  public DateTime? RevokedAt { get; set; }
  public Guid? ReplacedByTokenId { get; set; }
}
