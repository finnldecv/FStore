using FStore.Identity.Application.Services;

namespace FStore.Identity.UnitTests.Features;

/// <summary>Runs the work directly. The real gate's locking is covered by the integration tests on SQL Server.</summary>
internal sealed class PassThroughSessionGate : IUserSessionGate
{
  public Task<T> RunAsync<T>(string userId, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) =>
    work(cancellationToken);
}
