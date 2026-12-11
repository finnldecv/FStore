using FStore.Common.Models;
using FStore.Identity.Application.Services;
using MediatR;

namespace FStore.Identity.Application.Features.Users.Queries.GetUsers;

public class GetUsersQueryHandler : IRequestHandler<GetUsersQuery, PagedResult<UserSummaryDto>>
{
  private readonly IUserAdminService _users;

  public GetUsersQueryHandler(IUserAdminService users) => _users = users;

  public Task<PagedResult<UserSummaryDto>> Handle(GetUsersQuery request, CancellationToken cancellationToken)
  {
    var search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim();
    var role = string.IsNullOrWhiteSpace(request.Role) ? null : request.Role;
    var pageSize = Math.Min(request.PageSize, GetUsersQuery.MaxPageSize);

    return _users.ListAsync(search, role, request.PageNumber, pageSize, cancellationToken);
  }
}
