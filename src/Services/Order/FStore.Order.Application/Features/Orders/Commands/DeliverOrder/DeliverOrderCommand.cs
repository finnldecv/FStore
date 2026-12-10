using FStore.Order.Application.Features.Orders.DTOs;
using MediatR;

namespace FStore.Order.Application.Features.Orders.Commands.DeliverOrder;

/// <param name="AdminUserId">The admin performing the action. Used only for the audit log.</param>
public record DeliverOrderCommand(Guid OrderId, Guid AdminUserId = default) : IRequest<OrderDto>;
