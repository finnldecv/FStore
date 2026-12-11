using System.Security.Cryptography;
using System.Text;
using FStore.Common.Auth;
using FStore.Identity.Application.Services;
using FStore.Identity.Domain.Entities;
using FStore.Identity.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FStore.Identity.Infrastructure.Services;

public class RefreshTokenService : IRefreshTokenService
{
  private static readonly TimeSpan ConcurrentRotationWindow = TimeSpan.FromSeconds(10);

  private readonly IdentityDbContext _db;
  private readonly JwtOptions _options;

  public RefreshTokenService(IdentityDbContext db, IOptions<JwtOptions> options)
  {
    _db = db;
    _options = options.Value;
  }

  public async Task<IssuedRefreshToken> IssueAsync(string userId, string? ipAddress, CancellationToken cancellationToken)
  {
    var (issued, entity) = Create(userId, Guid.NewGuid(), ipAddress);
    _db.RefreshTokens.Add(entity);
    await _db.SaveChangesAsync(cancellationToken);
    return issued;
  }

  public Task<string?> FindUserIdAsync(string rawToken, CancellationToken cancellationToken)
  {
    var hash = Hash(rawToken);
    return _db.RefreshTokens
      .Where(t => t.TokenHash == hash)
      .Select(t => (string?)t.UserId)
      .FirstOrDefaultAsync(cancellationToken);
  }

  public async Task<RotationResult> RotateAsync(string rawToken, string? ipAddress, CancellationToken cancellationToken)
  {
    var hash = Hash(rawToken);
    var now = DateTime.UtcNow;

    // Inside the user's session gate the transaction already exists (and holds the user's row lock); the gate commits it.
    var ownsTransaction = _db.Database.CurrentTransaction is null;
    var transaction = _db.Database.CurrentTransaction
      ?? await _db.Database.BeginTransactionAsync(cancellationToken);
    try
    {
      return await RotateCoreAsync(hash, ipAddress, now, ownsTransaction ? transaction : null, cancellationToken);
    }
    finally
    {
      if (ownsTransaction) await transaction.DisposeAsync();
    }
  }

  private async Task<RotationResult> RotateCoreAsync(
    string hash,
    string? ipAddress,
    DateTime now,
    Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction,
    CancellationToken cancellationToken)
  {

    var stored = await _db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
    if (stored is null)
      return new RotationResult(RotationStatus.Invalid);

    if (stored.RevokedAt is not null)
      return await RevokeFamilyAsReuseAsync(stored.FamilyId, now, transaction, cancellationToken);

    if (stored.UsedAt is not null)
      return await HandleUsedTokenAsync(stored, now, transaction, cancellationToken);

    if (stored.ExpiresAt <= now)
      return new RotationResult(RotationStatus.Invalid);

    // Claim the token atomically. Of two parallel refreshes with the same token only one gets a row back.
    var claimed = await _db.RefreshTokens
      .Where(t => t.Id == stored.Id && t.UsedAt == null && t.RevokedAt == null)
      .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), cancellationToken);

    if (claimed == 0)
    {
      var current = await _db.RefreshTokens.AsNoTracking()
        .FirstAsync(t => t.Id == stored.Id, cancellationToken);
      if (current.RevokedAt is not null)
        return await RevokeFamilyAsReuseAsync(current.FamilyId, now, transaction, cancellationToken);
      return await HandleUsedTokenAsync(current, now, transaction, cancellationToken);
    }

    var (issued, next) = Create(stored.UserId, stored.FamilyId, ipAddress);
    _db.RefreshTokens.Add(next);
    await _db.SaveChangesAsync(cancellationToken);

    await _db.RefreshTokens
      .Where(t => t.Id == stored.Id)
      .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReplacedByTokenId, next.Id), cancellationToken);

    if (transaction is not null) await transaction.CommitAsync(cancellationToken);
    return new RotationResult(RotationStatus.Rotated, stored.UserId, issued);
  }

  public async Task RevokeFamilyAsync(string rawToken, CancellationToken cancellationToken)
  {
    var hash = Hash(rawToken);
    var familyId = await _db.RefreshTokens
      .Where(t => t.TokenHash == hash)
      .Select(t => (Guid?)t.FamilyId)
      .FirstOrDefaultAsync(cancellationToken);

    if (familyId is null) return;

    await RevokeFamilyAsync(familyId.Value, DateTime.UtcNow, cancellationToken);
  }

  private async Task<RotationResult> RevokeFamilyAsReuseAsync(
    Guid familyId,
    DateTime now,
    Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction,
    CancellationToken cancellationToken)
  {
    await RevokeFamilyAsync(familyId, now, cancellationToken);
    if (transaction is not null) await transaction.CommitAsync(cancellationToken);
    return new RotationResult(RotationStatus.Reuse);
  }

  private async Task<RotationResult> HandleUsedTokenAsync(
    RefreshToken stored,
    DateTime now,
    Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction,
    CancellationToken cancellationToken)
  {
    if (stored.UsedAt is { } usedAt &&
        usedAt <= now &&
        now - usedAt <= ConcurrentRotationWindow &&
        stored.ReplacedByTokenId is not null)
    {
      if (transaction is not null) await transaction.CommitAsync(cancellationToken);
      return new RotationResult(RotationStatus.ConcurrentRotation);
    }

    return await RevokeFamilyAsReuseAsync(stored.FamilyId, now, transaction, cancellationToken);
  }

  private Task<int> RevokeFamilyAsync(Guid familyId, DateTime now, CancellationToken cancellationToken) =>
    _db.RefreshTokens
      .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
      .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);

  private (IssuedRefreshToken Issued, RefreshToken Entity) Create(string userId, Guid familyId, string? ipAddress)
  {
    var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    var now = DateTime.UtcNow;
    var expires = now.AddDays(_options.RefreshTokenDays);

    var entity = new RefreshToken
    {
      Id = Guid.NewGuid(),
      UserId = userId,
      TokenHash = Hash(raw),
      FamilyId = familyId,
      CreatedAt = now,
      ExpiresAt = expires,
      CreatedByIp = ipAddress is { Length: > 45 } ? ipAddress[..45] : ipAddress
    };

    return (new IssuedRefreshToken(raw, expires), entity);
  }

  internal static string Hash(string rawToken) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
}
