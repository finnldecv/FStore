using FStore.Common.Auth;

namespace FStore.Order.Application.Features.Orders;

/// <summary>
/// The authenticated caller of a user-facing use case. Handlers use it to enforce ownership
/// (an order is visible only to its owner or an Admin). Message consumers pass no requester.
/// </summary>
public sealed record Requester(Guid UserId, bool IsAdmin)
{
  public static Requester From(ICurrentUser user) => new(user.UserId, user.IsAdmin);

  public bool CanAccess(Guid ownerId) => IsAdmin || UserId == ownerId;
}
