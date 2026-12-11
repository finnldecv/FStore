using System.Data;
using FStore.Common.Exceptions;
using FStore.Common.Models;
using FStore.Identity.Application.Features.Users;
using FStore.Identity.Application.Services;
using FStore.Identity.Domain.Constants;
using FStore.Identity.Domain.Entities;
using FStore.Identity.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FStore.Identity.Infrastructure.Services;

public sealed class UserAdminService : IUserAdminService
{
  private readonly IdentityDbContext _db;
  private readonly ILogger<UserAdminService> _logger;

  public UserAdminService(IdentityDbContext db, ILogger<UserAdminService> logger)
  {
    _db = db;
    _logger = logger;
  }

  // ---------------------------------------------------------------- reads

  public async Task<PagedResult<UserSummaryDto>> ListAsync(
    string? search, string? role, int pageNumber, int pageSize, CancellationToken cancellationToken)
  {
    var query = _db.Users.AsNoTracking();

    if (role is not null)
    {
      query = query.Where(u => _db.UserRoles.Any(ur =>
        ur.UserId == u.Id && _db.Roles.Any(r => r.Id == ur.RoleId && r.Name == role)));
    }

    if (!string.IsNullOrWhiteSpace(search))
    {
      // LIKE is case-insensitive under the database's default collation. Wildcards typed by the admin are escaped.
      var pattern = "%" + search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[") + "%";
      query = query.Where(u =>
        EF.Functions.Like(u.Email!, pattern, "\\") ||
        EF.Functions.Like(u.FirstName, pattern, "\\") ||
        EF.Functions.Like(u.LastName, pattern, "\\") ||
        EF.Functions.Like(u.FirstName + " " + u.LastName, pattern, "\\"));
    }

    var total = await query.CountAsync(cancellationToken);

    var page = await query
      .OrderByDescending(u => u.CreatedAt).ThenByDescending(u => u.Id)
      .Skip((pageNumber - 1) * pageSize).Take(pageSize)
      .ToListAsync(cancellationToken);

    var rolesByUser = await RolesOfAsync(page.Select(u => u.Id).ToList(), cancellationToken);
    var now = DateTimeOffset.UtcNow;

    return new PagedResult<UserSummaryDto>
    {
      Items = page.Select(u => new UserSummaryDto(
        Guid.Parse(u.Id), u.Email ?? string.Empty, DisplayName(u),
        rolesByUser.GetValueOrDefault(u.Id) ?? [], IsLocked(u, now), u.CreatedAt)).ToList(),
      TotalCount = total,
      PageNumber = pageNumber,
      PageSize = pageSize
    };
  }

  public async Task<UserDto?> FindAsync(Guid userId, CancellationToken cancellationToken)
  {
    var id = userId.ToString();
    var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
    if (user is null) return null;

    var roles = (await RolesOfAsync([id], cancellationToken)).GetValueOrDefault(id) ?? [];
    return ToDto(user, roles);
  }

  // ---------------------------------------------------------------- changes

  public Task<UserDto> SetRolesAsync(Guid actorId, Guid targetId, IReadOnlyList<string> roles, CancellationToken cancellationToken) =>
    RunChangeAsync(actorId, targetId, async ctx =>
    {
      var wanted = roles.Select(r => UserRoles.All.First(a => a == r)).ToHashSet(StringComparer.Ordinal);
      var current = ctx.TargetRoles.ToHashSet(StringComparer.Ordinal);

      if (current.SetEquals(wanted))
        return ctx.Dto();

      var losesAdmin = current.Contains(UserRoles.Admin) && !wanted.Contains(UserRoles.Admin);
      if (losesAdmin && ctx.ActorId == ctx.TargetId)
        throw new ConflictException("You cannot remove your own Admin role.");

      if (losesAdmin && ctx.TargetIsUnlockedAdmin && ctx.UnlockedAdminIds.Count <= 1)
        throw new ConflictException("The last Admin cannot lose the Admin role.");

      var roleIds = await _db.Roles.ToDictionaryAsync(r => r.Name!, r => r.Id, cancellationToken);
      foreach (var name in wanted)
      {
        if (!roleIds.ContainsKey(name))
          throw new InvalidOperationException($"The role '{name}' is not seeded.");
      }

      var removeIds = current.Except(wanted).Select(n => roleIds[n]).ToList();
      if (removeIds.Count > 0)
      {
        await _db.UserRoles
          .Where(ur => ur.UserId == ctx.TargetId && removeIds.Contains(ur.RoleId))
          .ExecuteDeleteAsync(cancellationToken);
      }
      foreach (var name in wanted.Except(current))
        _db.UserRoles.Add(new IdentityUserRole<string> { UserId = ctx.TargetId, RoleId = roleIds[name] });

      Touch(ctx.Target);
      await _db.SaveChangesAsync(cancellationToken);
      await RevokeRefreshTokensAsync(ctx.TargetId, cancellationToken);

      var after = wanted.OrderBy(n => n, StringComparer.Ordinal).ToList();
      _logger.LogInformation(
        "Roles changed by admin {ActorId} for user {TargetId}: [{OldRoles}] -> [{NewRoles}]",
        ctx.ActorId, ctx.TargetId, string.Join(",", current.OrderBy(n => n)), string.Join(",", after));

      return ctx.Dto(after);
    }, cancellationToken);

  public Task<UserDto> LockAsync(Guid actorId, Guid targetId, CancellationToken cancellationToken) =>
    RunChangeAsync(actorId, targetId, async ctx =>
    {
      if (ctx.ActorId == ctx.TargetId)
        throw new ConflictException("You cannot lock your own account.");

      if (ctx.TargetIsLocked)
        return ctx.Dto();

      if (ctx.TargetIsUnlockedAdmin && ctx.UnlockedAdminIds.Count <= 1)
        throw new ConflictException("The last unlocked Admin cannot be locked.");

      ctx.Target.LockoutEnabled = true;
      ctx.Target.LockoutEnd = DateTimeOffset.MaxValue;
      Touch(ctx.Target);
      await _db.SaveChangesAsync(cancellationToken);
      await RevokeRefreshTokensAsync(ctx.TargetId, cancellationToken);

      _logger.LogInformation("Account locked by admin {ActorId}: user {TargetId} (was unlocked)", ctx.ActorId, ctx.TargetId);
      return ctx.Dto(isLocked: true);
    }, cancellationToken);

  public Task<UserDto> UnlockAsync(Guid actorId, Guid targetId, CancellationToken cancellationToken) =>
    RunChangeAsync(actorId, targetId, async ctx =>
    {
      if (!ctx.TargetIsLocked)
        return ctx.Dto();

      ctx.Target.LockoutEnd = null;
      ctx.Target.AccessFailedCount = 0;
      Touch(ctx.Target);
      await _db.SaveChangesAsync(cancellationToken);

      _logger.LogInformation("Account unlocked by admin {ActorId}: user {TargetId} (was locked)", ctx.ActorId, ctx.TargetId);
      return ctx.Dto(isLocked: false);
    }, cancellationToken);

  // ---------------------------------------------------------------- the locked transaction

  /// <summary>
  /// Runs one change in a serializable transaction: lock the actor and target rows (ascending id), then the Admin role
  /// rows; re-check the acting admin against the database; load the target; then run the change. A deadlock or lock
  /// timeout is retried once and then answers 409.
  /// </summary>
  private async Task<UserDto> RunChangeAsync(
    Guid actorId, Guid targetId, Func<ChangeContext, Task<UserDto>> change, CancellationToken cancellationToken)
  {
    for (var attempt = 1; ; attempt++)
    {
      try
      {
        _db.ChangeTracker.Clear();
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var actor = actorId.ToString();
        var target = targetId.ToString();
        await UserLocks.LockUsersAsync(_db, [actor, target], cancellationToken);

        var adminRoleId = await _db.Roles.Where(r => r.Name == UserRoles.Admin).Select(r => r.Id).FirstOrDefaultAsync(cancellationToken)
          ?? throw new InvalidOperationException("The Admin role is not seeded.");
        var unlockedAdmins = await UserLocks.LockUnlockedAdminsAsync(_db, adminRoleId, cancellationToken);

        await RequireActingAdminAsync(actor, adminRoleId, cancellationToken);

        var targetUser = await _db.Users.FirstOrDefaultAsync(u => u.Id == target, cancellationToken)
          ?? throw new NotFoundException("User", targetId);
        var targetRoles = (await RolesOfAsync([target], cancellationToken)).GetValueOrDefault(target) ?? [];

        var result = await change(new ChangeContext(actor, target, targetUser, targetRoles, unlockedAdmins));
        await transaction.CommitAsync(cancellationToken);
        return result;
      }
      catch (Exception ex) when (UserLocks.IsRetryable(ex))
      {
        if (attempt >= 2)
        {
          _logger.LogWarning(ex, "User change by admin {ActorId} on {TargetId} lost a lock conflict twice", actorId, targetId);
          throw new ConflictException("The change conflicted with another change. Try again.");
        }
      }
    }
  }

  /// <summary>The token may be minutes old, so the database decides: the account must exist, be unlocked and hold Admin.</summary>
  private async Task RequireActingAdminAsync(string actorId, string adminRoleId, CancellationToken cancellationToken)
  {
    var actor = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == actorId, cancellationToken);
    if (actor is null || IsLocked(actor, DateTimeOffset.UtcNow))
      throw new UnauthorizedException("Your account is no longer active. Please log in again.");

    var isAdmin = await _db.UserRoles.AnyAsync(ur => ur.UserId == actorId && ur.RoleId == adminRoleId, cancellationToken);
    if (!isAdmin)
      throw new ForbiddenException("You no longer have the Admin role.");
  }

  private Task<int> RevokeRefreshTokensAsync(string userId, CancellationToken cancellationToken)
  {
    var now = DateTime.UtcNow;
    return _db.RefreshTokens
      .Where(t => t.UserId == userId && t.RevokedAt == null)
      .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);
  }

  /// <summary>Changes the stamps so any code that compares them sees the user changed.</summary>
  private static void Touch(ApplicationUser user)
  {
    user.SecurityStamp = Guid.NewGuid().ToString();
    user.ConcurrencyStamp = Guid.NewGuid().ToString();
  }

  private async Task<Dictionary<string, List<string>>> RolesOfAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken)
  {
    if (userIds.Count == 0) return [];

    var rows = await (
      from ur in _db.UserRoles
      join r in _db.Roles on ur.RoleId equals r.Id
      where userIds.Contains(ur.UserId)
      select new { ur.UserId, r.Name }).ToListAsync(cancellationToken);

    return rows
      .GroupBy(x => x.UserId)
      .ToDictionary(g => g.Key, g => g.Select(x => x.Name!).OrderBy(n => n, StringComparer.Ordinal).ToList());
  }

  private static bool IsLocked(ApplicationUser user, DateTimeOffset now) =>
    user.LockoutEnabled && user.LockoutEnd is { } end && end > now;

  private static string DisplayName(ApplicationUser user)
  {
    var name = $"{user.FirstName} {user.LastName}".Trim();
    return name.Length > 0 ? name : user.Email ?? string.Empty;
  }

  private static UserDto ToDto(ApplicationUser user, IReadOnlyList<string> roles) =>
    new(Guid.Parse(user.Id), user.Email ?? string.Empty, DisplayName(user), user.FirstName, user.LastName,
      roles, IsLocked(user, DateTimeOffset.UtcNow), user.CreatedAt);

  private sealed class ChangeContext
  {
    private readonly IReadOnlyList<string> _targetRoles;

    public ChangeContext(string actorId, string targetId, ApplicationUser target, IReadOnlyList<string> targetRoles, List<string> unlockedAdminIds)
    {
      ActorId = actorId;
      TargetId = targetId;
      Target = target;
      _targetRoles = targetRoles;
      UnlockedAdminIds = unlockedAdminIds;
    }

    public string ActorId { get; }
    public string TargetId { get; }
    public ApplicationUser Target { get; }
    public IReadOnlyList<string> TargetRoles => _targetRoles;

    /// <summary>The unlocked Admins as counted under the lock, the target included when it is one.</summary>
    public List<string> UnlockedAdminIds { get; }

    public bool TargetIsUnlockedAdmin => UnlockedAdminIds.Contains(TargetId, StringComparer.OrdinalIgnoreCase);
    public bool TargetIsLocked => IsLocked(Target, DateTimeOffset.UtcNow);

    public UserDto Dto(IReadOnlyList<string>? roles = null, bool? isLocked = null)
    {
      var dto = ToDto(Target, roles ?? _targetRoles);
      return isLocked is null ? dto : dto with { IsLocked = isLocked.Value };
    }
  }
}
