using FStore.Identity.Application.Services;
using FStore.Identity.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FStore.Identity.Infrastructure.Services;

public sealed class UserSessionGate : IUserSessionGate
{
  private readonly IdentityDbContext _db;

  public UserSessionGate(IdentityDbContext db) => _db = db;

  public async Task<T> RunAsync<T>(string userId, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
  {
    // Nothing read before the lock may be reused after it.
    _db.ChangeTracker.Clear();

    await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
    await UserLocks.LockUsersAsync(_db, [userId], cancellationToken);

    var result = await work(cancellationToken);

    await transaction.CommitAsync(cancellationToken);
    return result;
  }
}
