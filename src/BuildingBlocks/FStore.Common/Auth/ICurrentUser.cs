namespace FStore.Common.Auth;

/// <summary>The authenticated caller, read from the validated token. Never trust ids from the route or body.</summary>
public interface ICurrentUser
{
  /// <summary>The token's <c>sub</c> claim. Throws <see cref="Exceptions.UnauthorizedException"/> when missing or not a Guid.</summary>
  Guid UserId { get; }

  bool IsAdmin { get; }

  /// <summary>True when one of the caller's <c>role</c> claims grants <paramref name="permission"/> (see <see cref="RolePermissions"/>).</summary>
  bool HasPermission(string permission);
}
