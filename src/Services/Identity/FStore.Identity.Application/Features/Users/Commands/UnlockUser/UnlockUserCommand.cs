using MediatR;

namespace FStore.Identity.Application.Features.Users.Commands.UnlockUser;

public record UnlockUserCommand(Guid UserId) : IRequest<UserDto>;
