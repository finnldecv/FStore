using FStore.Basket.Domain.Entities;
using MediatR;

namespace FStore.Basket.Application.Features.Baskets.Commands.SetBasketItem;

/// <summary>
/// Sets the quantity of one product in the caller's basket. Quantity 0 removes the line.
/// Name and price are never taken from the client: they come from Catalog.
/// </summary>
public record SetBasketItemCommand(Guid UserId, Guid ProductId, int Quantity) : IRequest<ShoppingCart>;
