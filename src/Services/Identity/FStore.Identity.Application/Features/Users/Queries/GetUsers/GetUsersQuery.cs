using FStore.Common.Models;
using MediatR;

namespace FStore.Identity.Application.Features.Users.Queries.GetUsers;

public record GetUsersQuery(string? Search = null, string? Role = null, int PageNumber = 1, int PageSize = 20)
  : IRequest<PagedResult<UserSummaryDto>>
{
  public const int DefaultPageSize = 20; // the same default as the parameter above
  public const int MaxPageSize = 50;
}
