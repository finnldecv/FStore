using FStore.Basket.Application.Features.Baskets.Commands.CheckoutBasket;
using FStore.Basket.Application.Features.Baskets.Commands.DeleteBasket;
using FStore.Basket.Application.Features.Baskets.Commands.SetBasketItem;
using FStore.Basket.Application.Features.Baskets.Queries.GetBasket;
using FStore.Common.Auth;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FStore.Basket.Api.Controllers;

/// <summary>Every action works on the caller's own basket. The user id comes from the token, never from the client.</summary>
[ApiController]
[Authorize]
[Route("api/[controller]")]
public class BasketController : ControllerBase
{
  private readonly IMediator _mediator;
  private readonly ICurrentUser _currentUser;

  public BasketController(IMediator mediator, ICurrentUser currentUser)
  {
    _mediator = mediator;
    _currentUser = currentUser;
  }

  public sealed record SetItemRequest(Guid ProductId, int Quantity);

  public sealed record CheckoutRequest(string ShippingAddress, string? Notes);

  [HttpGet]
  public async Task<IActionResult> Get()
  {
    var basket = await _mediator.Send(new GetBasketQuery(_currentUser.UserId));
    return basket is null ? NotFound() : Ok(basket);
  }

  [HttpPut("items")]
  public async Task<IActionResult> SetItem([FromBody] SetItemRequest request)
  {
    var basket = await _mediator.Send(new SetBasketItemCommand(_currentUser.UserId, request.ProductId, request.Quantity));
    return Ok(basket);
  }

  [HttpDelete]
  public async Task<IActionResult> Delete()
  {
    var deleted = await _mediator.Send(new DeleteBasketCommand(_currentUser.UserId));
    return deleted ? NoContent() : NotFound();
  }

  [HttpPost("checkout")]
  public async Task<IActionResult> Checkout([FromBody] CheckoutRequest request)
  {
    var success = await _mediator.Send(
      new CheckoutBasketCommand(_currentUser.UserId, request.ShippingAddress, request.Notes));

    if (!success)
      return BadRequest("Cannot checkout: Basket is empty or not found.");

    return Ok(new { message = "Checkout successful. Order is being processed." });
  }
}
