using FStore.Basket.Domain.Entities;

namespace FStore.Basket.Infrastructure.Data;

public interface IBasketRepository
{
  Task<ShoppingCart?> GetBasketAsync(Guid userId);
  Task SaveBasketAsync(ShoppingCart cart);
  Task DeleteBasketAsync(Guid userId);
  Task<IEnumerable<Guid>> GetUserIdsByProductAsync(Guid productId);

  /// <summary>
  /// Atomically marks the order's cart restore as done. Returns false if it was already marked.
  /// </summary>
  Task<bool> TryMarkRestoredAsync(Guid orderId);
}