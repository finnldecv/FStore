namespace FStore.Common.Exceptions;

/// <summary>A downstream dependency needed to serve the request is unavailable (maps to 503).</summary>
public class ServiceUnavailableException : Exception
{
  public ServiceUnavailableException(string message) : base(message) { }
}
