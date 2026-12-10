using AwesomeAssertions;
using FStore.Identity.Domain.Entities;
using FStore.Identity.Infrastructure.Data;
using FStore.Identity.Infrastructure.Services;
using FStore.Identity.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FStore.Identity.IntegrationTests;

public class RefreshTokenCleanupTests : IClassFixture<IdentityApiFactory>, IAsyncLifetime
{
  private readonly IdentityApiFactory _factory;
  private static readonly DateTime Now = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

  public RefreshTokenCleanupTests(IdentityApiFactory factory) => _factory = factory;

  public Task InitializeAsync() => _factory.ResetDatabaseAsync();
  public Task DisposeAsync() => Task.CompletedTask;

  private sealed class ThrowingScopeFactory(Action onCall) : IServiceScopeFactory
  {
    public IServiceScope CreateScope()
    {
      onCall();
      throw new InvalidOperationException("database down");
    }
  }

  private sealed class FixedTime : TimeProvider
  {
    public override DateTimeOffset GetUtcNow() => Now;
  }

  private RefreshTokenCleanupService Service(int graceDays = 1, bool enabled = true, IServiceScopeFactory? scopes = null) =>
    new(scopes ?? _factory.Services.GetRequiredService<IServiceScopeFactory>(),
      Options.Create(new RefreshTokenCleanupOptions { Enabled = enabled, GraceDays = graceDays }),
      new FixedTime(),
      NullLogger<RefreshTokenCleanupService>.Instance);

  private async Task<string> CreateUserAsync()
  {
    using var scope = _factory.Services.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var email = $"{Guid.NewGuid():N}@test.com";
    var user = new ApplicationUser { UserName = email, Email = email, FirstName = "A", LastName = "B" };
    (await users.CreateAsync(user, "Test_Pass_2026!")).Succeeded.Should().BeTrue();
    return user.Id;
  }

  private async Task<List<Guid>> SeedAsync(string userId, DateTime expiresAt, int count = 1, DateTime? revokedAt = null)
  {
    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
    var ids = new List<Guid>();
    var rows = Enumerable.Range(0, count).Select(_ =>
    {
      var id = Guid.NewGuid();
      ids.Add(id);
      return new RefreshToken
      {
        Id = id, UserId = userId, TokenHash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
        FamilyId = Guid.NewGuid(), ExpiresAt = expiresAt, CreatedAt = expiresAt.AddDays(-30), RevokedAt = revokedAt
      };
    });
    db.RefreshTokens.AddRange(rows);
    await db.SaveChangesAsync();
    return ids;
  }

  private async Task<HashSet<Guid>> RemainingAsync()
  {
    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
    return (await db.RefreshTokens.Select(t => t.Id).ToListAsync()).ToHashSet();
  }

  [Fact]
  public async Task DeletesRowsExpiredBeyondTheGraceAcrossMoreThanOneBatch()
  {
    var user = await CreateUserAsync();
    var old = await SeedAsync(user, Now.AddDays(-3), RefreshTokenCleanupService.BatchSize + 50);

    var deleted = await Service().RunOnceAsync(CancellationToken.None);

    deleted.Should().Be(old.Count);
    (await RemainingAsync()).Should().BeEmpty();
  }

  [Fact]
  public async Task KeepsRowsInsideTheGraceAndLiveRows()
  {
    var user = await CreateUserAsync();
    var inGrace = await SeedAsync(user, Now.AddHours(-2));
    var live = await SeedAsync(user, Now.AddDays(5));
    var expired = await SeedAsync(user, Now.AddDays(-2));

    var deleted = await Service().RunOnceAsync(CancellationToken.None);

    deleted.Should().Be(1);
    (await RemainingAsync()).Should().BeEquivalentTo(inGrace.Concat(live));
    (await RemainingAsync()).Should().NotContain(expired);
  }

  [Fact]
  public async Task ARevokedRowThatHasNotExpiredStays()
  {
    var user = await CreateUserAsync();
    var revoked = await SeedAsync(user, Now.AddDays(3), revokedAt: Now.AddDays(-5));

    var deleted = await Service().RunOnceAsync(CancellationToken.None);

    deleted.Should().Be(0);
    (await RemainingAsync()).Should().BeEquivalentTo(revoked);
  }

  [Fact]
  public async Task AZeroGraceDeletesAnythingAlreadyExpired()
  {
    var user = await CreateUserAsync();
    await SeedAsync(user, Now.AddMinutes(-1));
    var live = await SeedAsync(user, Now.AddMinutes(1));

    (await Service(graceDays: 0).RunOnceAsync(CancellationToken.None)).Should().Be(1);
    (await RemainingAsync()).Should().BeEquivalentTo(live);
  }

  [Fact]
  public async Task AFailedRunIsLoggedAndTheLoopKeepsGoing()
  {
    var calls = 0;
    var scopes = new ThrowingScopeFactory(() => Interlocked.Increment(ref calls));
    using var cts = new CancellationTokenSource();

    var loop = Service(scopes: scopes).RunLoopAsync(TimeSpan.FromMilliseconds(20), cts.Token);
    var deadline = DateTime.UtcNow.AddSeconds(10);
    while (Volatile.Read(ref calls) < 3 && DateTime.UtcNow < deadline) await Task.Delay(10);
    cts.Cancel();
    await loop;

    calls.Should().BeGreaterThanOrEqualTo(3);
  }

  [Fact]
  public async Task WhenDisabledNothingRunsAndTheServiceIsOffInTesting()
  {
    var user = await CreateUserAsync();
    await SeedAsync(user, Now.AddDays(-3));

    await Service(enabled: false).StartAsync(CancellationToken.None);

    (await RemainingAsync()).Should().HaveCount(1);
    _factory.Services.GetRequiredService<IOptions<RefreshTokenCleanupOptions>>().Value.Enabled.Should().BeFalse();
  }

  [Theory]
  [InlineData(4, 1, false)]
  [InlineData(5, 0, true)]
  [InlineData(1440, 30, true)]
  [InlineData(1441, 1, false)]
  [InlineData(60, 31, false)]
  [InlineData(60, -1, false)]
  public void OptionsAreValidated(int interval, int grace, bool valid) =>
    RefreshTokenCleanupOptions.IsValid(new RefreshTokenCleanupOptions { IntervalMinutes = interval, GraceDays = grace })
      .Should().Be(valid);
}
