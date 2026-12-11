using System.Security.Claims;
using FStore.Common.Exceptions;
using Microsoft.AspNetCore.Http;

namespace FStore.Common.Auth;

public sealed class HttpContextCurrentUser : ICurrentUser
{
  private const string SubClaim = "sub";

  private readonly IHttpContextAccessor _accessor;

  public HttpContextCurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

  private ClaimsPrincipal? Principal => _accessor.HttpContext?.User;

  public Guid UserId
  {
    get
    {
      var value = Principal?.FindFirst(SubClaim)?.Value;
      if (!Guid.TryParse(value, out var id))
        throw new UnauthorizedException("A valid user identity is required.");
      return id;
    }
  }

  public bool IsAdmin => Principal?.IsInRole(AuthPolicies.AdminRole) ?? false;

  public bool HasPermission(string permission)
  {
    var roles = Principal?.FindAll("role").Select(c => c.Value) ?? [];
    return RolePermissions.HasPermission(roles, permission);
  }
}
