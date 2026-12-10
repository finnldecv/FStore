namespace FStore.Order.Application.Notifications;

public sealed record UserContact(string Email, string DisplayName);

/// <summary>Finds where to send a user's email. Identity owns the addresses.</summary>
public interface IUserDirectory
{
  /// <returns>The contact, or null when the user does not exist.</returns>
  /// <exception cref="FStore.Common.Exceptions.ServiceUnavailableException">Identity could not be reached or refused the call.</exception>
  Task<UserContact?> GetContactAsync(Guid userId, CancellationToken ct = default);
}
