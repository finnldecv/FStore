namespace FStore.Common.Exceptions;

/// <summary>The caller is known but may not do this. Mapped to 403. Use it when a handler, not a policy, decides.</summary>
public class ForbiddenException : Exception
{
  public ForbiddenException(string message = "You do not have permission to do this.") : base(message) { }
}
