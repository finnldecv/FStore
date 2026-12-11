using FStore.Identity.Domain.Constants;
using Microsoft.AspNetCore.Identity;

namespace FStore.Identity.Infrastructure.Services;

public static class RoleSeeder
{
  /// <summary>Creates every role in <see cref="UserRoles.All"/> that does not exist yet. Safe to run repeatedly.</summary>
  public static async Task SeedAsync(RoleManager<IdentityRole> roleManager)
  {
    foreach (var role in UserRoles.All)
    {
      if (await roleManager.RoleExistsAsync(role)) continue;

      var result = await roleManager.CreateAsync(new IdentityRole(role));
      if (!result.Succeeded)
      {
        throw new InvalidOperationException(
          $"Could not create role '{role}': " + string.Join(", ", result.Errors.Select(e => e.Description)));
      }
    }
  }
}
