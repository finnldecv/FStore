using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using FStore.Identity.Application.Features.Auth.Commands.Login;
using FStore.Identity.Application.Features.Auth.Commands.Register;
using FStore.Identity.IntegrationTests.Fixtures;

namespace FStore.Identity.IntegrationTests.Controllers;

public class AuthControllerTests : IClassFixture<IdentityApiFactory>, IAsyncLifetime
{
  private readonly IdentityApiFactory _factory;
  private readonly HttpClient _client;

  public AuthControllerTests(IdentityApiFactory factory)
  {
    _factory = factory;
    _client = factory.CreateClient();
  }
  public Task InitializeAsync()
  {
    return _factory.ResetDatabaseAsync();
  }
  public Task DisposeAsync()
  {
    return Task.CompletedTask;
  }

  [Fact]
  public async Task RegisterWithValidDataReturnsSuccess()
  {
    var command = new RegisterCommand("newuser@test.com", "Password123!", "Mary", "Jane");

    var response = await _client.PostAsJsonAsync("/api/auth/register", command);

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var result = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>();
    result.Should().ContainKey("userId");
  }

  [Fact]
  public async Task LoginAfterRegistrationReturnsToken()
  {
    var regCommand = new RegisterCommand("login@test.com", "Password123!", "Mary", "Jane");
    await _client.PostAsJsonAsync("/api/auth/register", regCommand);

    var loginCommand = new LoginCommand("login@test.com", "Password123!");
    var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", loginCommand);

    loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    var result = await loginResponse.Content.ReadFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>();

    result.Should().ContainKey("accessToken");
    result!["accessToken"].GetString().Should().NotBeNullOrEmpty();
  }

  [Fact]
  public async Task LoginWithWrongPasswordReturnsUnauthorized()
  {
    await _client.PostAsJsonAsync("/api/auth/register",
      new RegisterCommand("wrongpass@test.com", "Password123!", "Mary", "Jane")
    );

    var loginCommand = new LoginCommand("wrongpass@test.com", "WrongPassword");
    var response = await _client.PostAsJsonAsync("/api/auth/login", loginCommand);

    response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
  }

  [Fact]
  public async Task LoginWithUnknownEmailReturnsTheSameMessageAsWrongPassword()
  {
    await _client.PostAsJsonAsync("/api/auth/register",
      new RegisterCommand("known@test.com", "Password123!", "Mary", "Jane")
    );

    var wrongPassword = await _client.PostAsJsonAsync("/api/auth/login", new LoginCommand("known@test.com", "WrongPassword"));
    var unknownEmail = await _client.PostAsJsonAsync("/api/auth/login", new LoginCommand("nobody@test.com", "WrongPassword"));

    unknownEmail.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    (await unknownEmail.Content.ReadAsStringAsync()).Should().Contain("Invalid email or password.");
    var a = System.Text.Json.JsonDocument.Parse(await wrongPassword.Content.ReadAsStringAsync()).RootElement.GetProperty("detail").GetString();
    var b = System.Text.Json.JsonDocument.Parse(await unknownEmail.Content.ReadAsStringAsync()).RootElement.GetProperty("detail").GetString();
    a.Should().Be(b);
  }

  [Fact]
  public async Task RegisterWithDuplicateEmailReturnsBadRequest()
  {
    var command = new RegisterCommand("dup@test.com", "Password123!", "Mary", "Jane");
    await _client.PostAsJsonAsync("/api/auth/register", command);

    var response = await _client.PostAsJsonAsync("/api/auth/register", command);

    response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  [Fact]
  public async Task RegisterWithWeakPasswordReturnsBadRequest()
  {
    var response = await _client.PostAsJsonAsync("/api/auth/register",
      new RegisterCommand("weak@test.com", "abc", "Mary", "Jane"));

    response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
  }

  [Fact]
  public void StartupFailsFastWithoutAdminSettingsOutsideTesting()
  {
    using var factory = _factory.WithWebHostBuilder(builder =>
    {
      builder.UseEnvironment("Production");
      builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
      {
        ["AdminSettings:Email"] = "",
        ["AdminSettings:Password"] = ""
      }));
    });

    var act = () => factory.CreateClient();

    act.Should().Throw<Exception>().Which.ToString().Should().Contain("AdminSettings:Email and AdminSettings:Password are required");
  }

  [Fact]
  public void StartupFailsFastWithoutAJwtSigningKey()
  {
    using var factory = _factory.WithWebHostBuilder(builder =>
    {
      builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
      {
        ["Jwt:SigningKeyBase64"] = ""
      }));
    });

    var act = () => factory.CreateClient();

    act.Should().Throw<Exception>().Which.ToString().Should().Contain("Jwt:SigningKeyBase64");
  }
}
