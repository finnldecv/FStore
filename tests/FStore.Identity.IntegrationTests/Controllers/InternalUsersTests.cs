using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AwesomeAssertions;
using FStore.Common.Auth;
using FStore.Identity.Application.Features.Auth.Commands.Login;
using FStore.Identity.Application.Features.Auth.Commands.Register;
using FStore.Identity.Application.Features.Users.Queries.GetUserContact;
using FStore.Identity.IntegrationTests.Fixtures;
using FStore.Identity.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FStore.Identity.IntegrationTests.Controllers;

public class InternalUsersTests : IClassFixture<IdentityApiFactory>, IAsyncLifetime
{
  private readonly IdentityApiFactory _factory;

  public InternalUsersTests(IdentityApiFactory factory) => _factory = factory;

  public Task InitializeAsync() => _factory.ResetDatabaseAsync();
  public Task DisposeAsync() => Task.CompletedTask;

  private HttpClient ClientWith(string? token)
  {
    var client = _factory.CreateClient();
    if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    return client;
  }

  private async Task<(Guid Id, string AccessToken)> RegisterAndLogin(string email)
  {
    var anonymous = ClientWith(null);
    var reg = await anonymous.PostAsJsonAsync("/api/auth/register", new RegisterCommand(email, "Password123!", "Mary", "Jane"));
    var id = Guid.Parse((await reg.Content.ReadFromJsonAsync<Dictionary<string, string>>())!["userId"]);
    var login = await anonymous.PostAsJsonAsync("/api/auth/login", new LoginCommand(email, "Password123!"));
    var body = await login.Content.ReadFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>();
    return (id, body!["accessToken"].GetString()!);
  }

  [Fact]
  public async Task AServiceTokenCanReadAUsersContact()
  {
    var (id, _) = await RegisterAndLogin("contact@test.com");
    var token = _factory.Services.GetRequiredService<IServiceTokenProvider>().CreateToken("order-api");

    var response = await ClientWith(token).GetAsync($"/api/internal/users/{id}/contact");

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var contact = await response.Content.ReadFromJsonAsync<UserContactDto>();
    contact!.Email.Should().Be("contact@test.com");
    contact.DisplayName.Should().Be("Mary Jane");
  }

  [Fact]
  public async Task AnUnknownUserIs404()
  {
    var token = _factory.Services.GetRequiredService<IServiceTokenProvider>().CreateToken("order-api");

    var response = await ClientWith(token).GetAsync($"/api/internal/users/{Guid.NewGuid()}/contact");

    response.StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  [Fact]
  public async Task CustomersAndAnonymousCallersAreRejected()
  {
    var (id, customerToken) = await RegisterAndLogin("customer@test.com");

    (await ClientWith(null).GetAsync($"/api/internal/users/{id}/contact")).StatusCode
      .Should().Be(HttpStatusCode.Unauthorized);
    (await ClientWith(customerToken).GetAsync($"/api/internal/users/{id}/contact")).StatusCode
      .Should().Be(HttpStatusCode.Forbidden);
  }

  [Fact]
  public async Task AnAdminTokenIsNotAServiceToken()
  {
    var (id, _) = await RegisterAndLogin("admin2@test.com");
    using (var scope = _factory.Services.CreateScope())
    {
      var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
      await users.AddToRoleAsync((await users.FindByIdAsync(id.ToString()))!, "Admin");
    }
    var login = await ClientWith(null).PostAsJsonAsync("/api/auth/login", new LoginCommand("admin2@test.com", "Password123!"));
    var body = await login.Content.ReadFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>();
    var adminToken = body!["accessToken"].GetString()!;

    (await ClientWith(adminToken).GetAsync($"/api/internal/users/{Guid.NewGuid()}/contact")).StatusCode
      .Should().Be(HttpStatusCode.Forbidden);
  }
}
