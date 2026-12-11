using FStore.Identity.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace FStore.Identity.Infrastructure.Services;

/// <summary>
/// The row locks that serialize login, refresh and the admin commands. Locks are always taken in one fixed order:
/// user rows in ascending id, then the Admin role rows. Every lock is held until the transaction ends.
/// </summary>
internal static class UserLocks
{
  /// <summary>Takes an exclusive lock on each user's row, ascending by id. A missing user is skipped.</summary>
  public static async Task LockUsersAsync(IdentityDbContext db, IEnumerable<string> userIds, CancellationToken cancellationToken)
  {
    foreach (var id in userIds.Distinct(StringComparer.Ordinal).OrderBy(i => i, StringComparer.Ordinal))
    {
      await db.Database
        .SqlQuery<string>($"SELECT Id AS Value FROM AspNetUsers WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id}")
        .ToListAsync(cancellationToken);
    }
  }

  /// <summary>
  /// Locks every row of <c>AspNetUserRoles</c> for the Admin role (a key-range lock, so nobody can add one either) and
  /// returns the ids of the unlocked Admins.
  /// <para>
  /// Only the role rows are locked, not the other Admins' user rows. Every change that can alter this count (a role
  /// change, a lock, an unlock) takes this same range lock before it writes, so while it is held the other Admins' state
  /// cannot change. Locking those user rows as well would take locks outside the fixed order and could deadlock two
  /// admin commands against each other.
  /// </para>
  /// </summary>
  public static Task<List<string>> LockUnlockedAdminsAsync(IdentityDbContext db, string adminRoleId, CancellationToken cancellationToken) =>
    db.Database
      .SqlQuery<string>($"""
        SELECT u.Id AS Value
        FROM AspNetUserRoles r WITH (UPDLOCK, HOLDLOCK)
        JOIN AspNetUsers u ON u.Id = r.UserId
        WHERE r.RoleId = {adminRoleId}
          AND NOT (u.LockoutEnabled = 1 AND u.LockoutEnd > SYSDATETIMEOFFSET())
        """)
      .ToListAsync(cancellationToken);

  /// <summary>True for a deadlock victim (1205) or a lock timeout (1222) anywhere in the exception chain.</summary>
  public static bool IsRetryable(Exception exception)
  {
    for (var e = exception; e is not null; e = e.InnerException)
    {
      if (e is SqlException { Number: 1205 or 1222 }) return true;
    }
    return false;
  }
}
