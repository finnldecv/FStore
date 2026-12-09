namespace FStore.Common.Auth;

public static class AuthPolicies
{
  public const string Authenticated = "Authenticated";
  public const string AdminOnly = "AdminOnly";
  public const string CustomerOrAdmin = "CustomerOrAdmin";

  public const string AdminRole = "Admin";
  public const string CustomerRole = "Customer";
}
