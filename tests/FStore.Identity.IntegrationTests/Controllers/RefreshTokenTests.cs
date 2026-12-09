using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using FStore.Identity.Application.Features.Auth.Commands.Login;
using FStore.Identity.Application.Features.Auth.Commands.Register;
using FStore.Identity.Domain.Entities;
using FStore.Identity.Infrastructure.Data;
using FStore.Identity.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Identity.IntegrationTests.Controllers;

public class RefreshTokenTests : IClassFixture<IdentityApiFactory>, IAsyncLifetime
{
  private const string Cookie = "fstore_refresh";
  private readonly IdentityApiFactory _factory;
  private readonly HttpClient _client;

  public RefreshTokenTests(IdentityApiFactory factory)
  {
    _factory = factory;
    // Cookies are passed by hand: the cookie is Secure and the test server speaks plain HTTP.
    _client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
  }

  public Task InitializeAsync() => _factory.ResetDatabaseAsync();
  public Task DisposeAsync() => Task.CompletedTask;

  private async Task<HttpResponseMessage> LoginAsync(string email = "user@test.com")
  {
    await _client.PostAsJsonAsync("/api/auth/register", new RegisterCommand(email, "Password123!", "Mary", "Jane"));
    return await _client.PostAsJsonAsync("/api/auth/login", new LoginCommand(email, "Password123!"));
  }

  private static string? RefreshCookieFrom(HttpResponseMessage response) =>
    SetCookieHeader(response)?.Split(';')[0].Split('=', 2)[1];

  private static string? SetCookieHeader(HttpResponseMessage response) =>
    response.Headers.TryGetValues("Set-Cookie", out var values)
      ? values.FirstOrDefault(v => v.StartsWith(Cookie + "="))
      : null;

  private Task<HttpResponseMessage> RefreshAsync(string? cookie)
  {
    var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
    if (cookie is not null) request.Headers.Add("Cookie", $"{Cookie}={cookie}");
    return _client.SendAsync(request);
  }

  private Task<HttpResponseMessage> LogoutAsync(string? cookie)
  {
    var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
    if (cookie is not null) request.Headers.Add("Cookie", $"{Cookie}={cookie}");
    return _client.SendAsync(request);
  }

  [Fact]
  public async Task LoginSetsAnHttpOnlyStrictCookieAndKeepsTheRefreshTokenOutOfTheBody()
  {
    var response = await LoginAsync();

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var header = SetCookieHeader(response)!;
    header.ToLowerInvariant().Should().Contain("httponly").And.Contain("samesite=strict").And.Contain("secure").And.Contain("path=/identity/api/auth").And.Contain("max-age=");

    var raw = RefreshCookieFrom(response)!;
    var body = await response.Content.ReadAsStringAsync();
    body.Should().NotContain(raw);
    using var json = JsonDocument.Parse(body);
    json.RootElement.TryGetProperty("accessToken", out _).Should().BeTrue();
    json.RootElement.TryGetProperty("expiresAt", out _).Should().BeTrue();
    json.RootElement.GetProperty("user").GetProperty("email").GetString().Should().Be("user@test.com");
    json.RootElement.TryGetProperty("refreshToken", out _).Should().BeFalse();
  }

  [Fact]
  public async Task RefreshRotatesTheCookieAndReturnsANewAccessToken()
  {
    var first = RefreshCookieFrom(await LoginAsync())!;

    var response = await RefreshAsync(first);

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var second = RefreshCookieFrom(response)!;
    second.Should().NotBe(first);
    var body = await response.Content.ReadFromJsonAsync<Dictionary<string, JsonElement>>();
    body!["accessToken"].GetString().Should().NotBeNullOrEmpty();

    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
    var tokens = await db.RefreshTokens.OrderBy(t => t.CreatedAt).ToListAsync();
    tokens.Should().HaveCount(2);
    tokens[0].UsedAt.Should().NotBeNull();
    tokens[0].ReplacedByTokenId.Should().Be(tokens[1].Id);
    tokens[1].FamilyId.Should().Be(tokens[0].FamilyId);
    tokens[1].UsedAt.Should().BeNull();
  }

  [Fact]
  public async Task OnlyTheHashIsStored()
  {
    var raw = RefreshCookieFrom(await LoginAsync())!;

    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
    var stored = await db.RefreshTokens.SingleAsync();
    stored.TokenHash.Should().NotBe(raw).And.HaveLength(64);
  }

  [Fact]
  public async Task ReusingAUsedTokenRevokesTheWholeFamily()
  {
    var first = RefreshCookieFrom(await LoginAsync())!;
    var second = RefreshCookieFrom(await RefreshAsync(first))!;
    using (var scope = _factory.Services.CreateScope())
    {
      var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
      await db.RefreshTokens
        .Where(t => t.UsedAt != null)
        .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, DateTime.UtcNow.AddSeconds(-11)));
    }

    var reuse = await RefreshAsync(first);
    var newest = await RefreshAsync(second);

    reuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    newest.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    SetCookieHeader(reuse)!.ToLowerInvariant().Should().Contain("expires=").And.Contain("1970");
  }

  [Fact]
  public async Task TwoParallelRefreshesWithinTheOverlapWindowDoNotRevokeTheSuccessor()
  {
    var first = RefreshCookieFrom(await LoginAsync())!;

    var results = await Task.WhenAll(RefreshAsync(first), RefreshAsync(first));

    results.Select(r => r.StatusCode).Should().BeEquivalentTo(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict });
    var successor = RefreshCookieFrom(results.Single(r => r.StatusCode == HttpStatusCode.OK))!;
    (await RefreshAsync(successor)).StatusCode.Should().Be(HttpStatusCode.OK);
    using var scope = _factory.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
    (await db.RefreshTokens.AllAsync(t => t.RevokedAt == null)).Should().BeTrue();
  }

  [Fact]
  public async Task LogoutRevokesTheFamilyAndClearsTheCookie()
  {
    var raw = RefreshCookieFrom(await LoginAsync())!;

    var logout = await LogoutAsync(raw);

    logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
    SetCookieHeader(logout).Should().NotBeNull();
    (await RefreshAsync(raw)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }

  [Fact]
  public async Task LogoutWithoutACookieIsStillNoContent()
  {
    (await LogoutAsync(null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
  }

  [Fact]
  public async Task RefreshWithoutOrWithAnUnknownCookieIsUnauthorized()
  {
    (await RefreshAsync(null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    (await RefreshAsync("not-a-real-token")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }

  [Fact]
  public async Task AnExpiredTokenIsUnauthorized()
  {
    var raw = RefreshCookieFrom(await LoginAsync())!;
    using (var scope = _factory.Services.CreateScope())
    {
      var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
      await db.RefreshTokens.ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
    }

    (await RefreshAsync(raw)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }

  [Fact]
  public async Task ALockedOutUserCannotRefresh()
  {
    var raw = RefreshCookieFrom(await LoginAsync("locked@test.com"))!;
    using (var scope = _factory.Services.CreateScope())
    {
      var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
      var user = (await users.FindByEmailAsync("locked@test.com"))!;
      await users.SetLockoutEnabledAsync(user, true);
      await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddDays(1));
    }

    (await RefreshAsync(raw)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }
}
