namespace FStore.Identity.Application.Features.Users;

public record UserSummaryDto(
  Guid Id,
  string Email,
  string DisplayName,
  IReadOnlyList<string> Roles,
  bool IsLocked,
  DateTime CreatedAt);

public record UserDto(
  Guid Id,
  string Email,
  string DisplayName,
  string FirstName,
  string LastName,
  IReadOnlyList<string> Roles,
  bool IsLocked,
  DateTime CreatedAt);
