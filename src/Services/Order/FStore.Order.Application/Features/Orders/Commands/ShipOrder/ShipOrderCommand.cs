using FStore.Order.Application.Features.Orders.DTOs;
using MediatR;

namespace FStore.Order.Application.Features.Orders.Commands.ShipOrder;

/// <param name="AdminUserId">The admin performing the action. Used only for the audit log.</param>
public record ShipOrderCommand(Guid OrderId, Guid AdminUserId = default) : IRequest<OrderDto>;
