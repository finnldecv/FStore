using FStore.Common.Models;
using FStore.Order.Application.Features.Orders.DTOs;
using FStore.Order.Domain.Enums;
using MediatR;

namespace FStore.Order.Application.Features.Orders.Queries.GetOrders;

/// <summary>Admin list of every order. <paramref name="PageSize"/> above <see cref="MaxPageSize"/> is capped.</summary>
public record GetOrdersQuery(OrderStatus? Status = null, int PageNumber = 1, int PageSize = 20)
  : IRequest<PagedResult<OrderSummaryDto>>
{
  public const int MaxPageSize = 50;
}
