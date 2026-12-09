using System.Text.Json.Serialization;
using MediatR;

namespace FStore.Identity.Application.Features.Auth.Commands.Login;

public record LoginCommand(string Email, string Password) : IRequest<AuthSession>
{
  /// <summary>Set by the controller from the request, never read from the body.</summary>
  [JsonIgnore]
  public string? IpAddress { get; init; }
}
