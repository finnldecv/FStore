using AwesomeAssertions;
using FStore.Basket.Infrastructure.Data;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace FStore.Basket.IntegrationTests;

/// <summary>The checkout attempt record against a real Redis, because its guarantees live in a Lua script.</summary>
public class CheckoutAttemptRepositoryTests : IAsyncLifetime
{
  private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine").Build();
  private IConnectionMultiplexer _connection = null!;
  private RedisBasketRepository _repository = null!;
  private readonly Guid _userId = Guid.NewGuid();
  private static readonly IReadOnlyList<CheckoutAttemptItem> Items = [new(Guid.NewGuid(), 2)];

  public async Task InitializeAsync()
  {
    await _redis.StartAsync();
    _connection = await ConnectionMultiplexer.ConnectAsync(_redis.GetConnectionString());
    _repository = new RedisBasketRepository(_connection);
  }

  public async Task DisposeAsync()
  {
    _connection.Dispose();
    await _redis.DisposeAsync();
  }

  private Task<CheckoutAttemptResult> Begin(string fingerprint = "A", Guid? id = null) =>
    _repository.BeginCheckoutAttemptAsync(_userId, fingerprint, Items, id ?? Guid.NewGuid());

  [Fact]
  public async Task ConcurrentRequestsWithTheSameFingerprintAllGetOneId()
  {
    var results = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => Begin()));

    results.Select(r => r.CheckoutId).Distinct().Should().HaveCount(1);
    results.Count(r => r.Outcome == CheckoutAttemptOutcome.Created).Should().Be(1);
    results.Count(r => r.Outcome == CheckoutAttemptOutcome.Reused).Should().Be(29);
  }

  [Fact]
  public async Task SequentialRetriesReuseTheId()
  {
    var first = await Begin();
    var second = await Begin();

    first.Outcome.Should().Be(CheckoutAttemptOutcome.Created);
    second.Should().Be(new CheckoutAttemptResult(CheckoutAttemptOutcome.Reused, first.CheckoutId));
  }

  [Fact]
  public async Task AChangedFingerprintIsBlockedWhileUnresolvedAndKeepsTheOriginalId()
  {
    var first = await Begin("A");

    var changed = await Begin("B");

    changed.Should().Be(new CheckoutAttemptResult(CheckoutAttemptOutcome.Blocked, first.CheckoutId));
    (await Begin("A")).CheckoutId.Should().Be(first.CheckoutId);
  }

  [Fact]
  public async Task AnUnresolvedAttemptNeverExpires()
  {
    await Begin();

    var ttl = await _connection.GetDatabase().KeyTimeToLiveAsync(RedisBasketRepository.CheckoutKey(_userId));

    ttl.Should().BeNull();
  }

  [Fact]
  public async Task ResolvingKeepsTheIdentityForSevenDaysAndOnlyOnce()
  {
    var first = await Begin();

    (await _repository.ResolveCheckoutAttemptAsync(_userId, first.CheckoutId)).Should().BeTrue();
    (await _repository.ResolveCheckoutAttemptAsync(_userId, first.CheckoutId)).Should().BeFalse();

    var ttl = await _connection.GetDatabase().KeyTimeToLiveAsync(RedisBasketRepository.CheckoutKey(_userId));
    ttl.Should().NotBeNull();
    ttl!.Value.Should().BeLessThanOrEqualTo(RedisBasketRepository.ResolvedRetention)
      .And.BeGreaterThan(RedisBasketRepository.ResolvedRetention - TimeSpan.FromMinutes(1));
    (await _repository.GetCheckoutAttemptAsync(_userId))!.State.Should().Be(CheckoutAttemptState.Resolved);
  }

  [Fact]
  public async Task ResolvingAnotherIdDoesNothing()
  {
    await Begin();

    (await _repository.ResolveCheckoutAttemptAsync(_userId, Guid.NewGuid())).Should().BeFalse();

    (await _repository.GetCheckoutAttemptAsync(_userId))!.State.Should().Be(CheckoutAttemptState.InFlight);
  }

  [Fact]
  public async Task AfterResolutionAChangedOrRepeatedCheckoutGetsANewId()
  {
    var first = await Begin("A");
    await _repository.ResolveCheckoutAttemptAsync(_userId, first.CheckoutId);

    var changed = await Begin("B");

    changed.Outcome.Should().Be(CheckoutAttemptOutcome.Created);
    changed.CheckoutId.Should().NotBe(first.CheckoutId);
    // The new attempt is unresolved again: no expiry.
    (await _connection.GetDatabase().KeyTimeToLiveAsync(RedisBasketRepository.CheckoutKey(_userId))).Should().BeNull();
  }

  [Fact]
  public async Task AtTheRetentionBoundaryTheResolvedIdentityIsGoneAndTheNextCheckoutIsNew()
  {
    var first = await Begin("A");
    await _repository.ResolveCheckoutAttemptAsync(_userId, first.CheckoutId);
    var db = _connection.GetDatabase();

    // Just before the boundary the identity is still stored; at the boundary Redis drops it.
    await db.KeyExpireAsync(RedisBasketRepository.CheckoutKey(_userId), TimeSpan.FromSeconds(30));
    (await _repository.GetCheckoutAttemptAsync(_userId))!.CheckoutId.Should().Be(first.CheckoutId);
    await db.KeyExpireAsync(RedisBasketRepository.CheckoutKey(_userId), TimeSpan.FromMilliseconds(1));
    await Task.Delay(50);

    (await _repository.GetCheckoutAttemptAsync(_userId)).Should().BeNull();
    (await Begin("A")).Outcome.Should().Be(CheckoutAttemptOutcome.Created);
  }
}
