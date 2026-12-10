namespace FStore.Common.Auth;

public static class AuthPolicies
{
  public const string Authenticated = "Authenticated";
  public const string AdminOnly = "AdminOnly";
  public const string CustomerOrAdmin = "CustomerOrAdmin";

  public const string AdminRole = "Admin";
  public const string CustomerRole = "Customer";

  /// <summary>Held only by service-to-service tokens (<see cref="IServiceTokenProvider"/>), never by a user.</summary>
  public const string ServiceRole = "Service";
  public const string ServiceOnly = "ServiceOnly";
}
