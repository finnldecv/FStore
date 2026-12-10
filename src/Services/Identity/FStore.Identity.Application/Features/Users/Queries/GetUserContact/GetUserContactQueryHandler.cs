using FStore.Common.Exceptions;
using FStore.Identity.Domain.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;

namespace FStore.Identity.Application.Features.Users.Queries.GetUserContact;

public class GetUserContactQueryHandler : IRequestHandler<GetUserContactQuery, UserContactDto>
{
  private readonly UserManager<ApplicationUser> _userManager;

  public GetUserContactQueryHandler(UserManager<ApplicationUser> userManager) => _userManager = userManager;

  public async Task<UserContactDto> Handle(GetUserContactQuery request, CancellationToken ct)
  {
    var user = await _userManager.FindByIdAsync(request.UserId.ToString());

    if (user is null || string.IsNullOrWhiteSpace(user.Email))
    {
      throw new NotFoundException("User", request.UserId);
    }

    var name = $"{user.FirstName} {user.LastName}".Trim();
    return new UserContactDto(request.UserId, user.Email, name.Length > 0 ? name : user.Email);
  }
}
