using Microsoft.AspNetCore.Identity;

namespace FStore.Identity.Domain.Entities;

public class ApplicationUser : IdentityUser
{
  public string FirstName { get; set; } = string.Empty;
  public string LastName { get; set; } = string.Empty;

  /// <summary>UTC time the account was created. Rows that existed before this column get the migration time.</summary>
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}