using FStore.Common.Auth;
using FStore.Identity.Application.Services;
using MediatR;

namespace FStore.Identity.Application.Features.Users.Commands.UnlockUser;

public class UnlockUserCommandHandler : IRequestHandler<UnlockUserCommand, UserDto>
{
  private readonly IUserAdminService _users;
  private readonly ICurrentUser _currentUser;

  public UnlockUserCommandHandler(IUserAdminService users, ICurrentUser currentUser)
  {
    _users = users;
    _currentUser = currentUser;
  }

  public Task<UserDto> Handle(UnlockUserCommand request, CancellationToken cancellationToken) =>
    _users.UnlockAsync(_currentUser.UserId, request.UserId, cancellationToken);
}
