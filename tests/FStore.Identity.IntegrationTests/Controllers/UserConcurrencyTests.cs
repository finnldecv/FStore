using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using FStore.Identity.Domain.Constants;
using FStore.Identity.IntegrationTests.Fixtures;

namespace FStore.Identity.IntegrationTests.Controllers;

/// <summary>Real SQL Server. Each test repeats the race, because one lucky ordering proves nothing.</summary>
public class UserConcurrencyTests : UsersTestBase
{
  public UserConcurrencyTests(IdentityApiFactory factory) : base(factory) { }

  private const int Rounds = 12;
  private static readonly string[] Admin = [UserRoles.Admin];
  private static readonly string[] Customer = [UserRoles.Customer];

  private static async Task<HttpStatusCode[]> RaceAsync(params Func<Task<HttpResponseMessage>>[] calls)
  {
    var gate = new TaskCompletionSource();
    var tasks = calls.Select(async call =>
    {
      await gate.Task;
      using var response = await call();
      return response.StatusCode;
    }).ToArray();
    gate.SetResult();
    return await Task.WhenAll(tasks);
  }

  [Fact]
  public async Task TwoAdminsDemotingEachOtherLeaveExactlyOne()
  {
    for (var i = 0; i < Rounds; i++)
    {
      await Factory.ResetDatabaseAsync();
      var a = await CreateUserAsync($"a{i}@test.com", Admin);
      var b = await CreateUserAsync($"b{i}@test.com", Admin);

      var results = await RaceAsync(
        () => PutRolesAsync(a.Token, b.Id, UserRoles.Customer),
        () => PutRolesAsync(b.Token, a.Id, UserRoles.Customer));

      results.Count(r => r == HttpStatusCode.OK).Should().Be(1, $"round {i}: {string.Join(",", results)}");
      // The loser's own demotion committed first, so the acting-admin check refuses it.
      results.Single(r => r != HttpStatusCode.OK).Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Conflict);

      var admins = (await RolesInDbAsync(a.Id)).Contains(UserRoles.Admin).CompareTo(false) + (await RolesInDbAsync(b.Id)).Contains(UserRoles.Admin).CompareTo(false);
      admins.Should().Be(1, $"round {i}");
    }
  }

  [Fact]
  public async Task TwoAdminsLockingEachOtherLeaveExactlyOneUnlocked()
  {
    for (var i = 0; i < Rounds; i++)
    {
      await Factory.ResetDatabaseAsync();
      var a = await CreateUserAsync($"a{i}@test.com", Admin);
      var b = await CreateUserAsync($"b{i}@test.com", Admin);

      var results = await RaceAsync(
        () => PostAsync(a.Token, $"/api/users/{b.Id}/lock"),
        () => PostAsync(b.Token, $"/api/users/{a.Id}/lock"));

      results.Count(r => r == HttpStatusCode.OK).Should().Be(1, $"round {i}: {string.Join(",", results)}");
      results.Single(r => r != HttpStatusCode.OK).Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Conflict);

      var locked = (await IsLockedInDbAsync(a.Id) ? 1 : 0) + (await IsLockedInDbAsync(b.Id) ? 1 : 0);
      locked.Should().Be(1, $"round {i}");
    }
  }

  [Fact]
  public async Task ADemotionAndALockOfTheTwoAdminsLeaveExactlyOneUnlockedAdmin()
  {
    for (var i = 0; i < Rounds; i++)
    {
      await Factory.ResetDatabaseAsync();
      var a = await CreateUserAsync($"a{i}@test.com", Admin);
      var b = await CreateUserAsync($"b{i}@test.com", Admin);

      var results = await RaceAsync(
        () => PutRolesAsync(a.Token, b.Id, UserRoles.Customer),
        () => PostAsync(b.Token, $"/api/users/{a.Id}/lock"));

      results.Count(r => r == HttpStatusCode.OK).Should().Be(1, $"round {i}: {string.Join(",", results)}");

      var unlockedAdmins = 0;
      foreach (var u in new[] { a, b })
        if ((await RolesInDbAsync(u.Id)).Contains(UserRoles.Admin) && !await IsLockedInDbAsync(u.Id)) unlockedAdmins++;
      unlockedAdmins.Should().Be(1, $"round {i}");
    }
  }

  [Fact]
  public async Task ManyAdminsChangingEachOtherAtOnceNeverLeaveZeroAdmins()
  {
    for (var i = 0; i < 4; i++)
    {
      await Factory.ResetDatabaseAsync();
      var admins = new List<TestUser>();
      for (var n = 0; n < 4; n++) admins.Add(await CreateUserAsync($"a{n}-{i}@test.com", Admin));

      // everyone demotes the next one, in a ring
      var results = await RaceAsync(admins
        .Select((actor, n) => (Func<Task<HttpResponseMessage>>)(() => PutRolesAsync(actor.Token, admins[(n + 1) % admins.Count].Id, UserRoles.Customer)))
        .ToArray());

      results.Should().OnlyContain(r => r == HttpStatusCode.OK || r == HttpStatusCode.Forbidden || r == HttpStatusCode.Conflict,
        string.Join(",", results));
      var remaining = 0;
      foreach (var u in admins)
        if ((await RolesInDbAsync(u.Id)).Contains(UserRoles.Admin)) remaining++;
      remaining.Should().BeGreaterThanOrEqualTo(1, $"round {i}: {string.Join(",", results)}");
    }
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task AnUnlockRacingTheDemotionOrLockOfItsAuthorEndsConsistent(bool lockInsteadOfDemote)
  {
    for (var i = 0; i < Rounds; i++)
    {
      await Factory.ResetDatabaseAsync();
      var a = await CreateUserAsync($"a{i}@test.com", Admin);
      var b = await CreateUserAsync($"b{i}@test.com", Admin);
      var target = await CreateUserAsync($"t{i}@test.com", Customer);
      (await PostAsync(b.Token, $"/api/users/{target.Id}/lock")).StatusCode.Should().Be(HttpStatusCode.OK);

      var results = await RaceAsync(
        () => PostAsync(a.Token, $"/api/users/{target.Id}/unlock"),
        () => lockInsteadOfDemote
          ? PostAsync(b.Token, $"/api/users/{a.Id}/lock")
          : PutRolesAsync(b.Token, a.Id, UserRoles.Customer));

      results[1].Should().Be(HttpStatusCode.OK, "B is a valid admin and A cannot block B");
      var targetLocked = await IsLockedInDbAsync(target.Id);
      var aStillAdmin = (await RolesInDbAsync(a.Id)).Contains(UserRoles.Admin) && !await IsLockedInDbAsync(a.Id);
      aStillAdmin.Should().BeFalse($"round {i}: A was demoted or locked");

      if (results[0] == HttpStatusCode.OK)
        targetLocked.Should().BeFalse($"round {i}: the unlock committed before the change to A");
      else
      {
        results[0].Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
        targetLocked.Should().BeTrue($"round {i}: a refused unlock must not write");
      }
    }
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ARefreshOrLoginRacingARoleChangeOrLockIsNeverLeftWithOldState(bool refresh)
  {
    for (var i = 0; i < Rounds; i++)
    {
      await Factory.ResetDatabaseAsync();
      var admin = await CreateUserAsync($"boss{i}@test.com", Admin);
      var email = $"u{i}@test.com";
      var user = await CreateUserAsync(email, Customer);

      string? cookie = null;
      if (refresh)
      {
        var first = await LoginAsync(email);
        cookie = first.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("fstore_refresh=")).Split(';')[0];
      }

      var lockIt = i % 2 == 1;
      var results = await RaceAsync(
        () => lockIt ? PostAsync(admin.Token, $"/api/users/{user.Id}/lock") : PutRolesAsync(admin.Token, user.Id, UserRoles.Vendor, UserRoles.Customer),
        async () =>
        {
          if (!refresh) return await LoginAsync(email);
          var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
          request.Headers.Add("Cookie", cookie);
          return await Factory.CreateClient().SendAsync(request);
        });

      results[0].Should().Be(HttpStatusCode.OK);

      // Whatever the order, no token family from the old state may be active now.
      var activeAfter = await ActiveRefreshTokensAsync(user.Id);
      if (lockIt)
      {
        activeAfter.Should().Be(0, $"round {i}: locked users hold no active session");
        results[1].Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Unauthorized, HttpStatusCode.Conflict);
      }
      else
      {
        // Either the session was created first and then revoked (0 active), or it was created after the change
        // and so carries the new roles. A login that returned old roles with an active token would be the bug.
        results[1].Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Unauthorized, HttpStatusCode.Conflict);
        if (activeAfter > 0)
        {
          // The only active session was issued after the change: a fresh login now must match it.
          var verify = await LoginAsync(email);
          var roles = RolesInToken((await verify.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!);
          roles.Should().BeEquivalentTo([UserRoles.Vendor, UserRoles.Customer]);
        }
      }
    }
  }

  [Fact]
  public async Task ALoginThatWinsTheRaceReturnsTokensWithTheRolesThatWereReadUnderTheLock()
  {
    for (var i = 0; i < Rounds; i++)
    {
      await Factory.ResetDatabaseAsync();
      var admin = await CreateUserAsync($"boss{i}@test.com", Admin);
      var email = $"u{i}@test.com";
      var user = await CreateUserAsync(email, Customer);

      string? accessToken = null;
      var results = await RaceAsync(
        () => PutRolesAsync(admin.Token, user.Id, UserRoles.Vendor),
        async () =>
        {
          var login = await LoginAsync(email);
          if (login.IsSuccessStatusCode)
            accessToken = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
          return login;
        });

      results[0].Should().Be(HttpStatusCode.OK);
      results[1].Should().Be(HttpStatusCode.OK);
      var roles = RolesInToken(accessToken!);

      if (roles.Contains(UserRoles.Vendor))
        roles.Should().BeEquivalentTo([UserRoles.Vendor]);
      else
      {
        roles.Should().BeEquivalentTo([UserRoles.Customer]);
        (await ActiveRefreshTokensAsync(user.Id)).Should().Be(0, $"round {i}: old-role session must be revoked");
      }
    }
  }
}
