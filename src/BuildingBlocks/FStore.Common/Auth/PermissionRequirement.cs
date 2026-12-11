using Microsoft.AspNetCore.Authorization;

namespace FStore.Common.Auth;

public sealed class PermissionRequirement(string permission) : IAuthorizationRequirement
{
  public string Permission { get; } = permission;
}

/// <summary>Succeeds when any of the caller's <c>role</c> claims maps to the permission. Nothing is stored in the token.</summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
  protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
  {
    if (context.User.Identity?.IsAuthenticated == true)
    {
      var roles = context.User.FindAll("role").Select(c => c.Value);
      if (RolePermissions.HasPermission(roles, requirement.Permission)) context.Succeed(requirement);
    }

    return Task.CompletedTask;
  }
}
