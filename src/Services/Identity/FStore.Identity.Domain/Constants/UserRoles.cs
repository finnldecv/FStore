namespace FStore.Identity.Domain.Constants;

/// <summary>
/// Role names stored in Identity. They must equal the names in <c>AuthPolicies</c> (FStore.Common),
/// which a test checks, because Identity does not reference those constants.
/// </summary>
public static class UserRoles
{
  public const string Customer = "Customer";
  public const string Admin = "Admin";
  public const string Vendor = "Vendor";

  public static readonly IReadOnlyList<string> All = [Customer, Admin, Vendor];
}
