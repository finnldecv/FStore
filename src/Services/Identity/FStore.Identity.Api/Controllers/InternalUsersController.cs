using FStore.Common.Auth;
using FStore.Identity.Application.Features.Users.Queries.GetUserContact;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FStore.Identity.Application.Controllers;

/// <summary>
/// Service-to-service endpoints. Only a service token (role Service) is accepted: a customer or an admin gets 403.
/// It is for other backends on the Docker network, not for browsers.
/// </summary>
[ApiController]
[Authorize(Policy = AuthPolicies.ServiceOnly)]
[Route("api/internal/users")]
public class InternalUsersController : ControllerBase
{
  private readonly IMediator _mediator;

  public InternalUsersController(IMediator mediator) => _mediator = mediator;

  /// <summary>The email address and display name of a user. 404 when the user does not exist.</summary>
  [HttpGet("{id:guid}/contact")]
  public async Task<IActionResult> GetContact(Guid id, CancellationToken ct)
    => Ok(await _mediator.Send(new GetUserContactQuery(id), ct));
}
