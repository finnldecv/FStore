using FStore.Common.Auth;
using FStore.Identity.Application.Services;
using MediatR;

namespace FStore.Identity.Application.Features.Users.Commands.SetUserRoles;

public class SetUserRolesCommandHandler : IRequestHandler<SetUserRolesCommand, UserDto>
{
  private readonly IUserAdminService _users;
  private readonly ICurrentUser _currentUser;

  public SetUserRolesCommandHandler(IUserAdminService users, ICurrentUser currentUser)
  {
    _users = users;
    _currentUser = currentUser;
  }

  public Task<UserDto> Handle(SetUserRolesCommand request, CancellationToken cancellationToken) =>
    _users.SetRolesAsync(_currentUser.UserId, request.UserId, request.Roles, cancellationToken);
}
