using MediatR;

namespace FStore.Identity.Application.Features.Users.Queries.GetUserContact;

/// <summary>Where to send a user a message. Used by other services through the internal endpoint only.</summary>
public record GetUserContactQuery(Guid UserId) : IRequest<UserContactDto>;

public record UserContactDto(Guid Id, string Email, string DisplayName);
