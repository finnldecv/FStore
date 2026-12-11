using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using AwesomeAssertions;
using FStore.Common.Auth;
using FStore.Identity.Application.Features.Auth.Commands.Register;
using FStore.Identity.Application.Services;
using FStore.Identity.Domain.Constants;
using FStore.Identity.Domain.Entities;
using FStore.Identity.IntegrationTests.Fixtures;
using FStore.Identity.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Identity.IntegrationTests.Controllers;

public class RolesTests : IClassFixture<IdentityApiFactory>, IAsyncLifetime
{
  private readonly IdentityApiFactory _factory;

  public RolesTests(IdentityApiFactory factory) => _factory = factory;

  public Task InitializeAsync() => _factory.ResetDatabaseAsync();
  public Task DisposeAsync() => Task.CompletedTask;

  [Fact]
  public void RoleNamesMatchTheAuthPolicyConstants()
  {
    UserRoles.Customer.Should().Be(AuthPolicies.CustomerRole);
    UserRoles.Admin.Should().Be(AuthPolicies.AdminRole);
    UserRoles.Vendor.Should().Be(AuthPolicies.VendorRole);
    UserRoles.All.Should().BeEquivalentTo(
      [AuthPolicies.CustomerRole, AuthPolicies.AdminRole, AuthPolicies.VendorRole]);
  }

  [Fact]
  public async Task SeedingIsIdempotentAndCreatesVendor()
  {
    using var scope = _factory.Services.CreateScope();
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

    await RoleSeeder.SeedAsync(roleManager);
    await RoleSeeder.SeedAsync(roleManager);

    var names = await roleManager.Roles.Select(r => r.Name).ToListAsync();
    names.Should().BeEquivalentTo(UserRoles.All);
    names.Should().OnlyHaveUniqueItems();
  }

  [Fact]
  public async Task TokenCarriesOneRoleClaimPerRole()
  {
    using var scope = _factory.Services.CreateScope();
    var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();

    var jwt = await tokens.GenerateToken("user-1", "v@test.com", "Vee", [UserRoles.Vendor, UserRoles.Customer]);

    var roles = new JwtSecurityTokenHandler().ReadJwtToken(jwt).Claims.Where(c => c.Type == "role").Select(c => c.Value);
    roles.Should().BeEquivalentTo([UserRoles.Vendor, UserRoles.Customer]);
  }

  [Fact]
  public async Task RegistrationAssignsOnlyCustomer()
  {
    var client = _factory.CreateClient();
    var response = await client.PostAsJsonAsync("/api/auth/register",
      new RegisterCommand("only-customer@test.com", "Password123!", "Cu", "Stomer"));
    response.EnsureSuccessStatusCode();

    using var scope = _factory.Services.CreateScope();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var user = await userManager.FindByEmailAsync("only-customer@test.com");

    (await userManager.GetRolesAsync(user!)).Should().BeEquivalentTo([UserRoles.Customer]);
  }
}
