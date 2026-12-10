using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FStore.Common.Auth;
using FStore.Common.Exceptions;
using Microsoft.Extensions.Logging;

namespace FStore.Order.Application.Notifications;

/// <summary>Calls Identity's internal endpoint with a short-lived service token.</summary>
public sealed class IdentityUserDirectory : IUserDirectory
{
  private readonly HttpClient _http;
  private readonly IServiceTokenProvider _tokens;
  private readonly ILogger<IdentityUserDirectory> _logger;

  public IdentityUserDirectory(HttpClient http, IServiceTokenProvider tokens, ILogger<IdentityUserDirectory> logger)
  {
    _http = http;
    _tokens = tokens;
    _logger = logger;
  }

  private sealed record ContactResponse(string Email, string DisplayName);

  public async Task<UserContact?> GetContactAsync(Guid userId, CancellationToken ct = default)
  {
    using var request = new HttpRequestMessage(HttpMethod.Get, $"api/internal/users/{userId}/contact");
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _tokens.CreateToken("order-api"));

    HttpResponseMessage response;
    try
    {
      response = await _http.SendAsync(request, ct);
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
    {
      _logger.LogError(ex, "Identity contact lookup for user {UserId} failed", userId);
      throw new ServiceUnavailableException("Identity is currently unavailable.");
    }

    using (response)
    {
      if (response.StatusCode == HttpStatusCode.NotFound) return null;

      if (!response.IsSuccessStatusCode)
      {
        _logger.LogError("Identity returned {StatusCode} for the contact of user {UserId}", (int)response.StatusCode, userId);
        throw new ServiceUnavailableException("Identity is currently unavailable.");
      }

      var body = await response.Content.ReadFromJsonAsync<ContactResponse>(
        new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web), ct);

      return body is null || string.IsNullOrWhiteSpace(body.Email)
        ? null
        : new UserContact(body.Email, body.DisplayName);
    }
  }
}
