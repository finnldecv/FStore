using FStore.Catalog.Application.Features.Categories.Queries.GetCategoryById;
using FStore.Catalog.Application.Features.Products.Commands.AssignProductOwner;
using FStore.Catalog.Application.Features.Products.Commands.CreateProduct;
using FStore.Catalog.Application.Features.Products.Commands.DeleteProduct;
using FStore.Catalog.Application.Features.Products.Commands.UpdateProduct;
using FStore.Catalog.Application.Features.Products.Queries.GetMyProducts;
using FStore.Catalog.Application.Features.Products.Queries.GetProducts;
using FStore.Common.Auth;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FStore.Catalog.Api.Controllers;

/// <summary>Body of <c>PUT /api/products/{id}/owner</c>. A null <c>ownerId</c> clears the owner.</summary>
public record AssignOwnerRequest(Guid? OwnerId);

[ApiController]
[Route("api/[controller]")]
public class ProductsController : ControllerBase
{
  private readonly IMediator _mediator;
  private readonly IAuthorizationService _authorization;

  public ProductsController(IMediator mediator, IAuthorizationService authorization)
  {
    _mediator = mediator;
    _authorization = authorization;
  }

  /// <summary>
  /// The two public reads stay anonymous, but a valid token that may edit any product also sees each product's owner id.
  /// Evaluated as the shared <c>products.edit.any</c> policy on the request's user (derived from the role claims).
  /// </summary>
  private async Task<bool> CallerMayEditAnyAsync() =>
    (await _authorization.AuthorizeAsync(User, Permissions.ProductsEditAny)).Succeeded;

  [HttpGet]
  public async Task<IActionResult> GetAll(
    [FromQuery] string? search,
    [FromQuery] Guid? categoryId,
    [FromQuery] decimal? minPrice,
    [FromQuery] decimal? maxPrice,
    [FromQuery] int pageNumber = 1,
    [FromQuery] int pageSize = 12,
    [FromQuery] ProductSortBy sortBy = ProductSortBy.Newest
  )
  {
    var result = await _mediator.Send(new GetProductsQuery(
      search, categoryId, minPrice,
      maxPrice, pageNumber, pageSize, sortBy,
      await CallerMayEditAnyAsync()
      )
    );
    return Ok(result);
  }

  // Declared before {id}: the literal segment must win over the id route.
  [HttpGet("mine")]
  [Authorize(Policy = Permissions.ProductsCreate)]
  public async Task<IActionResult> GetMine([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 12)
  {
    var result = await _mediator.Send(new GetMyProductsQuery(pageNumber, pageSize));
    return Ok(result);
  }

  [HttpGet("{id:guid}")]
  public async Task<IActionResult> GetById(Guid id)
  {
    var result = await _mediator.Send(new GetProductByIdQuery(id, await CallerMayEditAnyAsync()));
    return result is null ? NotFound() : Ok(result);
  }

  [HttpPost]
  [Authorize(Policy = Permissions.ProductsCreate)]
  public async Task<IActionResult> Create([FromBody] CreateProductCommand command)
  {
    var product = await _mediator.Send(command);

    return CreatedAtAction(nameof(GetById), new { id = product.Id }, product);
  }

  // Authenticated only: whether the caller may edit this product depends on its owner,
  // so the handler decides (403 for a non-owner, 404 for a missing product).
  [HttpPut("{id:guid}")]
  [Authorize]
  public async Task<IActionResult> Update(Guid id, [FromBody] UpdateProductCommand command)
  {
    if (id != command.Id) return BadRequest("Route id and body id do not match.");
    var updated = await _mediator.Send(command);
    if (!updated) return NotFound();

    var product = await _mediator.Send(new GetProductByIdQuery(id, await CallerMayEditAnyAsync()));
    return product is null ? NotFound() : Ok(product);
  }

  [HttpDelete("{id:guid}")]
  [Authorize]
  public async Task<IActionResult> Delete(Guid id)
  {
    var deleted = await _mediator.Send(new DeleteProductCommand(id));
    return deleted ? NoContent() : NotFound();
  }

  [HttpPut("{id:guid}/owner")]
  [Authorize(Policy = AuthPolicies.AdminOnly)]
  public async Task<IActionResult> AssignOwner(Guid id, [FromBody] AssignOwnerRequest body)
  {
    var assigned = await _mediator.Send(new AssignProductOwnerCommand(id, body.OwnerId));
    if (!assigned) return NotFound();

    var product = await _mediator.Send(new GetProductByIdQuery(id, IncludeOwner: true));
    return product is null ? NotFound() : Ok(product);
  }
}
