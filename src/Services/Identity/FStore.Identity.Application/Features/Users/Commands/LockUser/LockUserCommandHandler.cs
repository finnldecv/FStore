using FStore.Common.Auth;
using FStore.Identity.Application.Services;
using MediatR;

namespace FStore.Identity.Application.Features.Users.Commands.LockUser;

public class LockUserCommandHandler : IRequestHandler<LockUserCommand, UserDto>
{
  private readonly IUserAdminService _users;
  private readonly ICurrentUser _currentUser;

  public LockUserCommandHandler(IUserAdminService users, ICurrentUser currentUser)
  {
    _users = users;
    _currentUser = currentUser;
  }

  public Task<UserDto> Handle(LockUserCommand request, CancellationToken cancellationToken) =>
    _users.LockAsync(_currentUser.UserId, request.UserId, cancellationToken);
}
