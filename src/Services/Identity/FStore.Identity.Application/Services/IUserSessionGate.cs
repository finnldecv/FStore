namespace FStore.Identity.Application.Services;

/// <summary>
/// Serializes work on one user with the admin commands (role change, lock, unlock). The work runs in a transaction that
/// first takes an exclusive lock on the user's row, so login and refresh either commit before such a change (and the
/// change then revokes their tokens) or wait for it and see the new roles and lock state.
/// Callers must re-read the user inside <paramref name="work"/>, never reuse an entity loaded earlier.
/// </summary>
public interface IUserSessionGate
{
  /// <summary>Commits when <paramref name="work"/> returns and rolls back when it throws.</summary>
  Task<T> RunAsync<T>(string userId, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}
