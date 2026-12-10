using System.Text.Json;
using FStore.Basket.Domain.Entities;
using StackExchange.Redis;

namespace FStore.Basket.Infrastructure.Data;

public class RedisBasketRepository : IBasketRepository
{
  private readonly IDatabase _database;

  public RedisBasketRepository(IConnectionMultiplexer redis)
  {
    _database = redis.GetDatabase();
  }

  public async Task<ShoppingCart?> GetBasketAsync(Guid userId)
  {
    var data = await _database.StringGetAsync(userId.ToString());
    return data.IsNullOrEmpty ? null : JsonSerializer.Deserialize<ShoppingCart>(data.ToString());
  }

  public async Task SaveBasketAsync(ShoppingCart cart)
  {

    var data = JsonSerializer.Serialize(cart);
    await _database.StringSetAsync(cart.UserId.ToString(), data, TimeSpan.FromDays(7));


    foreach (var item in cart.Items)
    {
      await _database.SetAddAsync($"product:{item.ProductId}:users", cart.UserId.ToString());
    }
  }

  public async Task DeleteBasketAsync(Guid userId)
  {
    var existing = await GetBasketAsync(userId);

    if (existing is not null)
    {
      foreach (var item in existing.Items)
      {
        await _database.SetRemoveAsync($"product:{item.ProductId}:users", userId.ToString());
      }
    }

    await _database.KeyDeleteAsync(userId.ToString());
  }

  public async Task<IEnumerable<Guid>> GetUserIdsByProductAsync(Guid productId)
  {
    var members = await _database.SetMembersAsync($"product:{productId}:users");

    return members
        .Where(m => !m.IsNullOrEmpty)
        .Select(m => Guid.Parse(m.ToString()));
  }

  public async Task<bool> TryMarkRestoredAsync(Guid orderId)
  {
    return await _database.StringSetAsync(
      $"basket:restored:{orderId}", "1", TimeSpan.FromDays(7), When.NotExists);
  }

  /// <summary>How long a resolved attempt identity is kept after it was resolved.</summary>
  public static readonly TimeSpan ResolvedRetention = TimeSpan.FromDays(7);

  public static string CheckoutKey(Guid userId) => $"basket:checkout:{userId}";

  // One script, so concurrent requests cannot both pick an id. An unresolved attempt has no TTL on purpose.
  private const string BeginScript = @"
local state = redis.call('HGET', KEYS[1], 'state')
if state == 'InFlight' then
  local id = redis.call('HGET', KEYS[1], 'checkoutId')
  if redis.call('HGET', KEYS[1], 'fingerprint') == ARGV[1] then return {'Reused', id} end
  return {'Blocked', id}
end
redis.call('DEL', KEYS[1])
redis.call('HSET', KEYS[1], 'fingerprint', ARGV[1], 'checkoutId', ARGV[2], 'state', 'InFlight', 'items', ARGV[3], 'createdAt', ARGV[4])
return {'Created', ARGV[2]}";

  private const string ResolveScript = @"
if redis.call('HGET', KEYS[1], 'state') == 'InFlight' and redis.call('HGET', KEYS[1], 'checkoutId') == ARGV[1] then
  redis.call('HSET', KEYS[1], 'state', 'Resolved', 'resolvedAt', ARGV[2])
  redis.call('PEXPIRE', KEYS[1], ARGV[3])
  return 1
end
return 0";

  public async Task<CheckoutAttemptResult> BeginCheckoutAttemptAsync(
    Guid userId, string fingerprint, IReadOnlyList<CheckoutAttemptItem> items, Guid candidateCheckoutId)
  {
    var result = (RedisResult[])(await _database.ScriptEvaluateAsync(
      BeginScript,
      [CheckoutKey(userId)],
      [fingerprint, candidateCheckoutId.ToString(), JsonSerializer.Serialize(items), DateTimeOffset.UtcNow.ToString("O")]))!;

    var outcome = Enum.Parse<CheckoutAttemptOutcome>((string)result[0]!);
    return new CheckoutAttemptResult(outcome, Guid.Parse((string)result[1]!));
  }

  public async Task<CheckoutAttempt?> GetCheckoutAttemptAsync(Guid userId)
  {
    var entries = await _database.HashGetAllAsync(CheckoutKey(userId));
    if (entries.Length == 0) return null;

    var fields = entries.ToDictionary(e => e.Name.ToString(), e => e.Value.ToString());
    if (!fields.TryGetValue("checkoutId", out var id) || !Guid.TryParse(id, out var checkoutId)) return null;

    var items = fields.TryGetValue("items", out var json)
      ? JsonSerializer.Deserialize<List<CheckoutAttemptItem>>(json) ?? []
      : [];

    return new CheckoutAttempt(
      checkoutId,
      fields.GetValueOrDefault("fingerprint", string.Empty),
      Enum.TryParse<CheckoutAttemptState>(fields.GetValueOrDefault("state"), out var state) ? state : CheckoutAttemptState.InFlight,
      items);
  }

  public async Task<bool> ResolveCheckoutAttemptAsync(Guid userId, Guid checkoutId)
  {
    var result = await _database.ScriptEvaluateAsync(
      ResolveScript,
      [CheckoutKey(userId)],
      [checkoutId.ToString(), DateTimeOffset.UtcNow.ToString("O"), (long)ResolvedRetention.TotalMilliseconds]);
    return (long)result == 1;
  }
}
