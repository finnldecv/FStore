using FStore.Catalog.Domain.Entities;
using FStore.Common.Auth;

namespace FStore.Catalog.Application.Features.Products;

/// <summary>
/// The one place that decides who may change a product: a caller holding the <c>.any</c> permission, or one holding
/// the <c>.own</c> permission who owns the product. An unowned product is therefore Admin-only.
/// </summary>
public static class ProductAccess
{
  public static bool CanEdit(Product product, ICurrentUser user) =>
    Allowed(product, user, Permissions.ProductsEditAny, Permissions.ProductsEditOwn);

  public static bool CanDelete(Product product, ICurrentUser user) =>
    Allowed(product, user, Permissions.ProductsDeleteAny, Permissions.ProductsDeleteOwn);

  private static bool Allowed(Product product, ICurrentUser user, string any, string own)
  {
    if (user.HasPermission(any)) return true;
    return user.HasPermission(own) && product.OwnerId is { } owner && owner == user.UserId;
  }
}
