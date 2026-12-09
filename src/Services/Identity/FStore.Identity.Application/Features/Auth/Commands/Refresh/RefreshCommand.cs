using MediatR;

namespace FStore.Identity.Application.Features.Auth.Commands.Refresh;

/// <param name="RefreshToken">The raw token from the cookie. Null or empty means no cookie was sent.</param>
public record RefreshCommand(string? RefreshToken, string? IpAddress) : IRequest<AuthSession>;
