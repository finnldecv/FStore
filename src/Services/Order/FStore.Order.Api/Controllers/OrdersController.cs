using FStore.Common.Auth;
using FStore.Order.Application.Features.Orders;
using FStore.Order.Application.Features.Orders.Commands.CancelOrder;
using FStore.Order.Application.Features.Orders.Queries.GetOrderById;
using FStore.Order.Application.Features.Orders.Queries.GetOrdersByUser;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FStore.Order.Api.Controllers;

/// <summary>Orders are created only by the saga (BasketCheckoutEvent), never by a client. The caller comes from the token. Orders are only visible to their owner (or an Admin).</summary>
[ApiController]
[Authorize]
[Route("api/[controller]")]
public class OrdersController : ControllerBase
{
  private readonly IMediator _mediator;
  private readonly ICurrentUser _currentUser;

  public OrdersController(IMediator mediator, ICurrentUser currentUser)
  {
    _mediator = mediator;
    _currentUser = currentUser;
  }

  [HttpGet("{id:guid}")]
  public async Task<IActionResult> GetById(Guid id)
  {
    var result = await _mediator.Send(new GetOrderByIdQuery(id, Requester.From(_currentUser)));
    return result is null ? NotFound() : Ok(result);
  }

  [HttpGet("mine")]
  public async Task<IActionResult> GetMine()
      => Ok(await _mediator.Send(new GetOrdersByUserQuery(_currentUser.UserId)));

  [HttpDelete("{id:guid}")]
  public async Task<IActionResult> Cancel(Guid id, [FromBody] CancelRequest request)
  {
    var cancelled = await _mediator.Send(
      new CancelOrderCommand(id, request.Reason, Requester.From(_currentUser)));
    return cancelled ? NoContent() : NotFound();
  }
}

public record CancelRequest(string Reason);
