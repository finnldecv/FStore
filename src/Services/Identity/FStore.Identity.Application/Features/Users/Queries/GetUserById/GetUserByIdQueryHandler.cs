using FStore.Common.Exceptions;
using FStore.Identity.Application.Services;
using MediatR;

namespace FStore.Identity.Application.Features.Users.Queries.GetUserById;

public class GetUserByIdQueryHandler : IRequestHandler<GetUserByIdQuery, UserDto>
{
  private readonly IUserAdminService _users;

  public GetUserByIdQueryHandler(IUserAdminService users) => _users = users;

  public async Task<UserDto> Handle(GetUserByIdQuery request, CancellationToken cancellationToken) =>
    await _users.FindAsync(request.UserId, cancellationToken) ?? throw new NotFoundException("User", request.UserId);
}
