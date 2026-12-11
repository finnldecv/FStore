using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using FStore.Identity.Application.Features.Auth.Commands.Login;
using FStore.Identity.Application.Services;
using FStore.Identity.Domain.Entities;
using FStore.Identity.Infrastructure.Data;
using FStore.Identity.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Identity.IntegrationTests.Controllers;

public abstract class UsersTestBase : IClassFixture<IdentityApiFactory>, IAsyncLifetime
{
  protected const string Password = "Password123!";
  protected readonly IdentityApiFactory Factory;

  protected UsersTestBase(IdentityApiFactory factory) => Factory = factory;

  public Task InitializeAsync() => Factory.ResetDatabaseAsync();
  public Task DisposeAsync() => Task.CompletedTask;

  /// <summary>Creates a user straight in the database and returns a token as if they had just logged in.</summary>
  protected async Task<TestUser> CreateUserAsync(string email, string[] roles, DateTime? createdAt = null, string first = "Test", string last = "User")
  {
    using var scope = Factory.Services.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var user = new ApplicationUser { UserName = email, Email = email, FirstName = first, LastName = last };
    if (createdAt is not null) user.CreatedAt = createdAt.Value;

    (await users.CreateAsync(user, Password)).Succeeded.Should().BeTrue();
    (await users.AddToRolesAsync(user, roles)).Succeeded.Should().BeTrue();

    var token = await scope.ServiceProvider.GetRequiredService<ITokenService>()
      .GenerateToken(user.Id, email, email, roles);
    return new TestUser(Guid.Parse(user.Id), email, token);
  }

  protected HttpClient ClientFor(string? token)
  {
    var client = Factory.CreateClient();
    if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    return client;
  }

  protected Task<HttpResponseMessage> PutRolesAsync(string? token, Guid target, params string[] roles) =>
    ClientFor(token).PutAsJsonAsync($"/api/users/{target}/roles", new { roles });

  protected Task<HttpResponseMessage> PostAsync(string? token, string path) => ClientFor(token).PostAsync(path, null);

  protected async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
    (await response.Content.ReadFromJsonAsync<T>(new JsonSerializerOptions(JsonSerializerDefaults.Web)))!;

  protected async Task<T> WithDbAsync<T>(Func<IdentityDbContext, Task<T>> action)
  {
    using var scope = Factory.Services.CreateScope();
    return await action(scope.ServiceProvider.GetRequiredService<IdentityDbContext>());
  }

  protected Task<List<string>> RolesInDbAsync(Guid userId) => WithDbAsync(db =>
    (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id where ur.UserId == userId.ToString() select r.Name!)
      .ToListAsync());

  protected Task<bool> IsLockedInDbAsync(Guid userId) => WithDbAsync(async db =>
  {
    var u = await db.Users.AsNoTracking().FirstAsync(x => x.Id == userId.ToString());
    return u.LockoutEnabled && u.LockoutEnd > DateTimeOffset.UtcNow;
  });

  protected Task<int> ActiveRefreshTokensAsync(Guid userId) => WithDbAsync(db =>
    db.RefreshTokens.CountAsync(t => t.UserId == userId.ToString() && t.RevokedAt == null));

  protected async Task<HttpResponseMessage> LoginAsync(string email) =>
    await ClientFor(null).PostAsJsonAsync("/api/auth/login", new LoginCommand(email, Password));

  protected static string[] RolesInToken(string jwt) =>
    new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(jwt)
      .Claims.Where(c => c.Type == "role").Select(c => c.Value).ToArray();

  protected record TestUser(Guid Id, string Email, string Token);
}
