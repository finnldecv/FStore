using MediatR;

namespace FStore.Identity.Application.Features.Users.Commands.SetUserRoles;

public record SetUserRolesCommand(Guid UserId, IReadOnlyList<string> Roles) : IRequest<UserDto>;
