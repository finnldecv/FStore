namespace FStore.Order.Domain.Exceptions;

/// <summary>
/// An order status change that the state machine does not allow (for example shipping an order that is not paid).
/// Handlers map it to a 409 Conflict. It derives from <see cref="InvalidOperationException"/> so existing callers keep working.
/// </summary>
public class InvalidOrderTransitionException : InvalidOperationException
{
  public InvalidOrderTransitionException(string message) : base(message) { }
}
