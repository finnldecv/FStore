using FStore.Common.Auth;
using FStore.Common.Models;
using FStore.Identity.Application.Features.Users;
using FStore.Identity.Application.Features.Users.Commands.LockUser;
using FStore.Identity.Application.Features.Users.Commands.SetUserRoles;
using FStore.Identity.Application.Features.Users.Commands.UnlockUser;
using FStore.Identity.Application.Features.Users.Queries.GetUserById;
using FStore.Identity.Application.Features.Users.Queries.GetUsers;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FStore.Identity.Application.Controllers;

/// <summary>
/// User management for admins. The acting admin is the token's <c>sub</c>, and the service re-checks it
/// against the database on every change, because the token can be minutes old.
/// </summary>
[ApiController]
[Authorize(Policy = Permissions.UsersManage)]
[Route("api/users")]
public class UsersController : ControllerBase
{
  private readonly IMediator _mediator;

  public UsersController(IMediator mediator) => _mediator = mediator;

  [HttpGet]
  public async Task<ActionResult<PagedResult<UserSummaryDto>>> List(
    [FromQuery] string? search,
    [FromQuery] string? role,
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = GetUsersQuery.DefaultPageSize,
    CancellationToken ct = default)
    => Ok(await _mediator.Send(new GetUsersQuery(search, role, page, pageSize), ct));

  [HttpGet("{id:guid}")]
  public async Task<ActionResult<UserDto>> Get(Guid id, CancellationToken ct)
    => Ok(await _mediator.Send(new GetUserByIdQuery(id), ct));

  [HttpPut("{id:guid}/roles")]
  public async Task<ActionResult<UserDto>> SetRoles(Guid id, [FromBody] SetRolesRequest body, CancellationToken ct)
    => Ok(await _mediator.Send(new SetUserRolesCommand(id, body.Roles ?? []), ct));

  [HttpPost("{id:guid}/lock")]
  public async Task<ActionResult<UserDto>> Lock(Guid id, CancellationToken ct)
    => Ok(await _mediator.Send(new LockUserCommand(id), ct));

  [HttpPost("{id:guid}/unlock")]
  public async Task<ActionResult<UserDto>> Unlock(Guid id, CancellationToken ct)
    => Ok(await _mediator.Send(new UnlockUserCommand(id), ct));
}

public record SetRolesRequest(List<string>? Roles);
