using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using FStore.Common.Models;
using FStore.Identity.Application.Features.Users;
using FStore.Identity.Domain.Constants;
using FStore.Identity.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace FStore.Identity.IntegrationTests.Controllers;

public class UsersControllerTests : UsersTestBase
{
  public UsersControllerTests(IdentityApiFactory factory) : base(factory) { }

  private static readonly string[] Customer = [UserRoles.Customer];
  private static readonly string[] Admin = [UserRoles.Admin];

  // ---------------------------------------------------------------- authorization

  [Fact]
  public async Task NonAdminsGet403AndAnonymousGets401OnEveryEndpoint()
  {
    var customer = await CreateUserAsync("c@test.com", Customer);
    var vendor = await CreateUserAsync("v@test.com", [UserRoles.Vendor, UserRoles.Customer]);
    var target = await CreateUserAsync("t@test.com", Customer);
    var id = target.Id;

    foreach (var (token, expected) in new (string?, HttpStatusCode)[]
             { (customer.Token, HttpStatusCode.Forbidden), (vendor.Token, HttpStatusCode.Forbidden), (null, HttpStatusCode.Unauthorized) })
    {
      (await ClientFor(token).GetAsync("/api/users")).StatusCode.Should().Be(expected);
      (await ClientFor(token).GetAsync($"/api/users/{id}")).StatusCode.Should().Be(expected);
      (await PutRolesAsync(token, id, UserRoles.Vendor)).StatusCode.Should().Be(expected);
      (await PostAsync(token, $"/api/users/{id}/lock")).StatusCode.Should().Be(expected);
      (await PostAsync(token, $"/api/users/{id}/unlock")).StatusCode.Should().Be(expected);
    }

    (await RolesInDbAsync(id)).Should().BeEquivalentTo(Customer);
    (await IsLockedInDbAsync(id)).Should().BeFalse();
  }

  // ---------------------------------------------------------------- reads

  [Fact]
  public async Task ListFiltersByRoleAndSearchAndShowsLockState()
  {
    var admin = await CreateUserAsync("boss@test.com", Admin, first: "Boss", last: "Person");
    await CreateUserAsync("alice@test.com", Customer, first: "Alice", last: "Smith");
    var vendor = await CreateUserAsync("bob@shop.com", [UserRoles.Vendor, UserRoles.Customer], first: "Bob", last: "Jones");
    (await PostAsync(admin.Token, $"/api/users/{vendor.Id}/lock")).StatusCode.Should().Be(HttpStatusCode.OK);

    var vendors = await ReadAsync<PagedResult<UserSummaryDto>>(await ClientFor(admin.Token).GetAsync("/api/users?role=Vendor"));
    vendors.Items.Select(u => u.Email).Should().Equal("bob@shop.com");
    vendors.Items[0].IsLocked.Should().BeTrue();
    vendors.Items[0].Roles.Should().BeEquivalentTo([UserRoles.Customer, UserRoles.Vendor]);
    vendors.Items[0].DisplayName.Should().Be("Bob Jones");

    // email, first name, last name and the full name, in any case
    foreach (var term in new[] { "SHOP.COM", "alice", "jones", "bob jones" })
      (await ReadAsync<PagedResult<UserSummaryDto>>(await ClientFor(admin.Token).GetAsync($"/api/users?search={Uri.EscapeDataString(term)}")))
        .Items.Should().HaveCount(1, term);

    // wildcards typed by the admin are literal
    (await ReadAsync<PagedResult<UserSummaryDto>>(await ClientFor(admin.Token).GetAsync("/api/users?search=%25"))).Items.Should().BeEmpty();
    (await ReadAsync<PagedResult<UserSummaryDto>>(await ClientFor(admin.Token).GetAsync("/api/users?search=a_ice"))).Items.Should().BeEmpty();
  }

  [Fact]
  public async Task ListPagesInStableOrderAndCapsPageSize()
  {
    var admin = await CreateUserAsync("boss@test.com", Admin, createdAt: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    var same = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
    var ids = new List<Guid>();
    for (var i = 0; i < 5; i++)
      ids.Add((await CreateUserAsync($"u{i}@test.com", Customer, createdAt: same)).Id); // identical CreatedAt: Id breaks the tie

    var all = new List<string>();
    for (var page = 1; page <= 3; page++)
    {
      var result = await ReadAsync<PagedResult<UserSummaryDto>>(await ClientFor(admin.Token).GetAsync($"/api/users?page={page}&pageSize=2"));
      result.TotalCount.Should().Be(6);
      result.PageSize.Should().Be(2);
      all.AddRange(result.Items.Select(u => u.Id.ToString()));
    }

    all.Should().OnlyHaveUniqueItems().And.HaveCount(6);
    all.Take(5).Should().Equal(ids.Select(i => i.ToString()).OrderByDescending(i => i, StringComparer.Ordinal));
    all.Last().Should().Be(admin.Id.ToString()); // oldest last

    var capped = await ReadAsync<PagedResult<UserSummaryDto>>(await ClientFor(admin.Token).GetAsync("/api/users?pageSize=500"));
    capped.PageSize.Should().Be(50);
    (await ReadAsync<PagedResult<UserSummaryDto>>(await ClientFor(admin.Token).GetAsync("/api/users"))).PageSize.Should().Be(20);
  }

  [Theory]
  [InlineData("/api/users?role=Superuser")]
  [InlineData("/api/users?page=0")]
  [InlineData("/api/users?pageSize=0")]
  public async Task BadListInputIs400(string url)
  {
    var admin = await CreateUserAsync("boss@test.com", Admin);
    (await ClientFor(admin.Token).GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  [Fact]
  public async Task GetReturnsTheUserOr404()
  {
    var admin = await CreateUserAsync("boss@test.com", Admin);
    var user = await CreateUserAsync("u@test.com", Customer, first: "Una", last: "User");

    var ok = await ClientFor(admin.Token).GetAsync($"/api/users/{user.Id}");
    ok.StatusCode.Should().Be(HttpStatusCode.OK);
    var dto = await ReadAsync<UserDto>(ok);
    dto.Email.Should().Be("u@test.com");
    dto.FirstName.Should().Be("Una");
    dto.Roles.Should().Equal(UserRoles.Customer);

    (await ClientFor(admin.Token).GetAsync($"/api/users/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  // ---------------------------------------------------------------- roles

  [Fact]
  public async Task SetRolesReplacesTheWholeSet()
  {
    var admin = await CreateUserAsync("boss@test.com", Admin);
    var user = await CreateUserAsync("u@test.com", Customer);

    var response = await PutRolesAsync(admin.Token, user.Id, UserRoles.Vendor, UserRoles.Customer);
    response.StatusCode.Should().Be(HttpStatusCode.OK);
    (await ReadAsync<UserDto>(response)).Roles.Should().BeEquivalentTo([UserRoles.Vendor, UserRoles.Customer]);
    (await RolesInDbAsync(user.Id)).Should().BeEquivalentTo([UserRoles.Vendor, UserRoles.Customer]);

    // replace, not add
    (await PutRolesAsync(admin.Token, user.Id, UserRoles.Vendor)).StatusCode.Should().Be(HttpStatusCode.OK);
    (await RolesInDbAsync(user.Id)).Should().BeEquivalentTo([UserRoles.Vendor]);

    // the next login carries exactly the new roles
    var login = await LoginAsync("u@test.com");
    var body = await login.Content.ReadFromJsonAsync<JsonElement>();
    RolesInToken(body.GetProperty("accessToken").GetString()!).Should().BeEquivalentTo([UserRoles.Vendor]);
  }

  [Fact]
  public async Task SetRolesIsIdempotent()
  {
    var admin = await CreateUserAsync("boss@test.com", Admin);
    var user = await CreateUserAsync("u@test.com", Customer);
    await LoginAsync("u@test.com");

    (await PutRolesAsync(admin.Token, user.Id, UserRoles.Customer)).StatusCode.Should().Be(HttpStatusCode.OK);

    (await RolesInDbAsync(user.Id)).Should().BeEquivalentTo(Customer);
    (await ActiveRefreshTokensAsync(user.Id)).Should().Be(1, "an unchanged role set changes nothing");
  }

  public static IEnumerable<object[]> InvalidRoleSets() =>
  [
    [Array.Empty<string>()],
    [new[] { "Vendor", "Vendor" }],
    [new[] { "Wizard" }],
    [new[] { "Customer", "wizard" }]
  ];

  [Theory]
  [MemberData(nameof(InvalidRoleSets))]
  public async Task InvalidRoleSetsAre400AndNothingChanges(string[] roles)
  {
    var admin = await CreateUserAsync("boss@test.com", Admin);
    var user = await CreateUserAsync("u@test.com", Customer);

    (await PutRolesAsync(admin.Token, user.Id, roles)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

    (await RolesInDbAsync(user.Id)).Should().BeEquivalentTo(Customer);
  }

  [Fact]
  public async Task MissingBodyAndMissingUsersAreRejected()
  {
    var admin = await CreateUserAsync("boss@test.com", Admin);

    (await ClientFor(admin.Token).PutAsJsonAsync($"/api/users/{Guid.NewGuid()}/roles", new { })).StatusCode
      .Should().Be(HttpStatusCode.BadRequest);
    (await PutRolesAsync(admin.Token, Guid.NewGuid(), UserRoles.Vendor)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    (await PostAsync(admin.Token, $"/api/users/{Guid.NewGuid()}/lock")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    (await PostAsync(admin.Token, $"/api/users/{Guid.NewGuid()}/unlock")).StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  // ---------------------------------------------------------------- guard rails

  [Fact]
  public async Task AnAdminCannotRemoveTheirOwnAdminRoleEvenWhenOthersExist()
  {
    var admin = await CreateUserAsync("boss@test.com", Admin);
    await CreateUserAsync("other@test.com", Admin);

    var response = await PutRolesAsync(admin.Token, admin.Id, UserRoles.Customer);

    response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    (await RolesInDbAsync(admin.Id)).Should().BeEquivalentTo(Admin);
  }

  [Fact]
  public async Task TheOnlyAdminCannotDemoteOrLockThemselves()
  {
    var admin = await CreateUserAsync("boss@test.com", Admin);

    (await PutRolesAsync(admin.Token, admin.Id, UserRoles.Customer)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    (await PostAsync(admin.Token, $"/api/users/{admin.Id}/lock")).StatusCode.Should().Be(HttpStatusCode.Conflict);

    (await RolesInDbAsync(admin.Id)).Should().BeEquivalentTo(Admin);
    (await IsLockedInDbAsync(admin.Id)).Should().BeFalse();
  }

  [Fact]
  public async Task AnAdminMayAddRolesToThemselvesAndChangeOtherAdmins()
  {
    var a = await CreateUserAsync("a@test.com", Admin);
    var b = await CreateUserAsync("b@test.com", Admin);

    (await PutRolesAsync(a.Token, a.Id, UserRoles.Admin, UserRoles.Vendor)).StatusCode.Should().Be(HttpStatusCode.OK);
    (await PutRolesAsync(a.Token, b.Id, UserRoles.Customer)).StatusCode.Should().Be(HttpStatusCode.OK);

    (await RolesInDbAsync(b.Id)).Should().BeEquivalentTo([UserRoles.Customer]);
  }

  // ---------------------------------------------------------------- lock and unlock

  [Fact]
  public async Task LockAndUnlockAreIdempotentAndChangeLoginAccess()
  {
    var admin = await CreateUserAsync("boss@test.com", Admin);
    var user = await CreateUserAsync("u@test.com", Customer);

    for (var i = 0; i < 2; i++)
    {
      var locked = await PostAsync(admin.Token, $"/api/users/{user.Id}/lock");
      locked.StatusCode.Should().Be(HttpStatusCode.OK);
      (await ReadAsync<UserDto>(locked)).IsLocked.Should().BeTrue();
    }
    (await IsLockedInDbAsync(user.Id)).Should().BeTrue();
    (await LoginAsync("u@test.com")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

    for (var i = 0; i < 2; i++)
    {
      var unlocked = await PostAsync(admin.Token, $"/api/users/{user.Id}/unlock");
      unlocked.StatusCode.Should().Be(HttpStatusCode.OK);
      (await ReadAsync<UserDto>(unlocked)).IsLocked.Should().BeFalse();
    }
    (await LoginAsync("u@test.com")).StatusCode.Should().Be(HttpStatusCode.OK);
  }

  [Fact]
  public async Task UnlockingAnUnlockedAccountIsANoOp()
  {
    var admin = await CreateUserAsync("boss@test.com", Admin);
    var user = await CreateUserAsync("u@test.com", Customer);

    (await PostAsync(admin.Token, $"/api/users/{user.Id}/unlock")).StatusCode.Should().Be(HttpStatusCode.OK);
    (await IsLockedInDbAsync(user.Id)).Should().BeFalse();
  }

  // ---------------------------------------------------------------- sessions

  [Fact]
  public async Task ARoleChangeRevokesEveryRefreshToken()
  {
    var admin = await CreateUserAsync("boss@test.com", Admin);
    var user = await CreateUserAsync("u@test.com", Customer);
    var other = await CreateUserAsync("o@test.com", Customer);
    await LoginAsync("u@test.com");
    await LoginAsync("u@test.com");
    await LoginAsync("o@test.com");
    (await ActiveRefreshTokensAsync(user.Id)).Should().Be(2);

    (await PutRolesAsync(admin.Token, user.Id, UserRoles.Vendor, UserRoles.Customer)).StatusCode.Should().Be(HttpStatusCode.OK);

    (await ActiveRefreshTokensAsync(user.Id)).Should().Be(0);
    (await ActiveRefreshTokensAsync(other.Id)).Should().Be(1, "other users keep their sessions");
  }

  [Fact]
  public async Task ALockRevokesRefreshTokensAndTheCookieCannotRefresh()
  {
    var admin = await CreateUserAsync("boss@test.com", Admin);
    var user = await CreateUserAsync("u@test.com", Customer);
    var client = Factory.CreateClient();
    var login = await client.PostAsJsonAsync("/api/auth/login", new FStore.Identity.Application.Features.Auth.Commands.Login.LoginCommand("u@test.com", Password));
    var cookie = login.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("fstore_refresh=")).Split(';')[0];

    (await PostAsync(admin.Token, $"/api/users/{user.Id}/lock")).StatusCode.Should().Be(HttpStatusCode.OK);

    (await ActiveRefreshTokensAsync(user.Id)).Should().Be(0);
    var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
    refresh.Headers.Add("Cookie", cookie);
    (await Factory.CreateClient().SendAsync(refresh)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

    // unlock does not bring the old session back
    await PostAsync(admin.Token, $"/api/users/{user.Id}/unlock");
    var again = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
    again.Headers.Add("Cookie", cookie);
    (await Factory.CreateClient().SendAsync(again)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }

  // ---------------------------------------------------------------- stale tokens

  [Fact]
  public async Task ADemotedAdminWithAStillValidTokenCannotChangeAnything()
  {
    var stale = await CreateUserAsync("stale@test.com", Admin);
    var keeper = await CreateUserAsync("keeper@test.com", Admin);
    var target = await CreateUserAsync("t@test.com", Customer);
    (await PutRolesAsync(keeper.Token, stale.Id, UserRoles.Customer)).StatusCode.Should().Be(HttpStatusCode.OK);

    // The old token still says Admin, so the policy lets the request in. The database says otherwise.
    (await PutRolesAsync(stale.Token, stale.Id, UserRoles.Admin, UserRoles.Customer)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    (await PutRolesAsync(stale.Token, target.Id, UserRoles.Admin)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    (await PostAsync(stale.Token, $"/api/users/{target.Id}/lock")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    (await PostAsync(stale.Token, $"/api/users/{target.Id}/unlock")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

    (await RolesInDbAsync(stale.Id)).Should().BeEquivalentTo(Customer);
    (await RolesInDbAsync(target.Id)).Should().BeEquivalentTo(Customer);
    (await IsLockedInDbAsync(target.Id)).Should().BeFalse();
  }

  [Fact]
  public async Task ALockedAdminWithAStillValidTokenGets401AndNothingIsWritten()
  {
    var locked = await CreateUserAsync("locked@test.com", Admin);
    var keeper = await CreateUserAsync("keeper@test.com", Admin);
    var target = await CreateUserAsync("t@test.com", Customer);
    (await PostAsync(keeper.Token, $"/api/users/{locked.Id}/lock")).StatusCode.Should().Be(HttpStatusCode.OK);

    (await PutRolesAsync(locked.Token, target.Id, UserRoles.Vendor)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    (await PostAsync(locked.Token, $"/api/users/{target.Id}/lock")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    (await PostAsync(locked.Token, $"/api/users/{locked.Id}/unlock")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

    (await RolesInDbAsync(target.Id)).Should().BeEquivalentTo(Customer);
    (await IsLockedInDbAsync(locked.Id)).Should().BeTrue("a locked admin cannot unlock themselves");
  }

  [Fact]
  public async Task ADeletedAdminWithAStillValidTokenGets401()
  {
    var ghost = await CreateUserAsync("ghost@test.com", Admin);
    var target = await CreateUserAsync("t@test.com", Customer);
    await WithDbAsync(async db =>
    {
      await db.Users.Where(u => u.Id == ghost.Id.ToString()).ExecuteDeleteAsync();
      return 0;
    });

    (await PutRolesAsync(ghost.Token, target.Id, UserRoles.Vendor)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }
}
