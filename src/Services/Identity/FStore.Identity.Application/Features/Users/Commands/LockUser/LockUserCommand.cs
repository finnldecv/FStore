using MediatR;

namespace FStore.Identity.Application.Features.Users.Commands.LockUser;

public record LockUserCommand(Guid UserId) : IRequest<UserDto>;
