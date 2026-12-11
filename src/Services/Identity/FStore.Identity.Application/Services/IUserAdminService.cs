using FStore.Common.Models;
using FStore.Identity.Application.Features.Users;

namespace FStore.Identity.Application.Services;

/// <summary>
/// Admin operations on users. Every change runs in one serializable transaction with the guard rails, the acting-admin
/// check and the refresh-token revocation, so none of them can be split across transactions.
/// </summary>
public interface IUserAdminService
{
  Task<PagedResult<UserSummaryDto>> ListAsync(string? search, string? role, int pageNumber, int pageSize, CancellationToken cancellationToken);

  Task<UserDto?> FindAsync(Guid userId, CancellationToken cancellationToken);

  /// <summary>Replaces the target's whole role set.</summary>
  Task<UserDto> SetRolesAsync(Guid actorId, Guid targetId, IReadOnlyList<string> roles, CancellationToken cancellationToken);

  /// <summary>Idempotent: locking a locked account changes nothing.</summary>
  Task<UserDto> LockAsync(Guid actorId, Guid targetId, CancellationToken cancellationToken);

  /// <summary>Idempotent: unlocking an unlocked account changes nothing.</summary>
  Task<UserDto> UnlockAsync(Guid actorId, Guid targetId, CancellationToken cancellationToken);
}
