namespace FStore.Common.Auth;

/// <summary>Permission names. Roles map to these in <see cref="RolePermissions"/>.</summary>
public static class Permissions
{
  public const string ProductsCreate = "products.create";
  public const string ProductsEditOwn = "products.edit.own";
  public const string ProductsEditAny = "products.edit.any";
  public const string ProductsDeleteOwn = "products.delete.own";
  public const string ProductsDeleteAny = "products.delete.any";
  public const string OrdersManage = "orders.manage";
  public const string UsersManage = "users.manage";

  public static readonly IReadOnlyList<string> All =
  [
    ProductsCreate, ProductsEditOwn, ProductsEditAny, ProductsDeleteOwn, ProductsDeleteAny, OrdersManage, UsersManage
  ];
}
