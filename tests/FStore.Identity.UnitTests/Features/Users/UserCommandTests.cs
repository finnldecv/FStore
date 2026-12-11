using AwesomeAssertions;
using FStore.Common.Auth;
using FStore.Common.Exceptions;
using FStore.Common.Models;
using FStore.Identity.Application.Features.Users;
using FStore.Identity.Application.Features.Users.Commands.LockUser;
using FStore.Identity.Application.Features.Users.Commands.SetUserRoles;
using FStore.Identity.Application.Features.Users.Commands.UnlockUser;
using FStore.Identity.Application.Features.Users.Queries.GetUserById;
using FStore.Identity.Application.Features.Users.Queries.GetUsers;
using FStore.Identity.Application.Services;
using NSubstitute;

namespace FStore.Identity.UnitTests.Features.Users;

public class UserCommandTests
{
  private readonly IUserAdminService _users = Substitute.For<IUserAdminService>();
  private readonly ICurrentUser _current = Substitute.For<ICurrentUser>();
  private readonly Guid _actor = Guid.NewGuid();
  private readonly Guid _target = Guid.NewGuid();

  public UserCommandTests() => _current.UserId.Returns(_actor);

  private UserDto Dto() => new(_target, "a@b.com", "A B", "A", "B", ["Customer"], false, DateTime.UtcNow);

  [Fact]
  public async Task ActorComesFromTheCurrentUserNotTheRequest()
  {
    _users.SetRolesAsync(_actor, _target, Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>()).Returns(Dto());
    _users.LockAsync(_actor, _target, Arg.Any<CancellationToken>()).Returns(Dto());
    _users.UnlockAsync(_actor, _target, Arg.Any<CancellationToken>()).Returns(Dto());

    await new SetUserRolesCommandHandler(_users, _current).Handle(new SetUserRolesCommand(_target, ["Vendor"]), default);
    await new LockUserCommandHandler(_users, _current).Handle(new LockUserCommand(_target), default);
    await new UnlockUserCommandHandler(_users, _current).Handle(new UnlockUserCommand(_target), default);

    await _users.Received(1).SetRolesAsync(_actor, _target, Arg.Is<IReadOnlyList<string>>(r => r.Single() == "Vendor"), Arg.Any<CancellationToken>());
    await _users.Received(1).LockAsync(_actor, _target, Arg.Any<CancellationToken>());
    await _users.Received(1).UnlockAsync(_actor, _target, Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task MissingUserIsNotFound()
  {
    _users.FindAsync(_target, Arg.Any<CancellationToken>()).Returns((UserDto?)null);

    var act = () => new GetUserByIdQueryHandler(_users).Handle(new GetUserByIdQuery(_target), default);

    await act.Should().ThrowAsync<NotFoundException>();
  }

  [Theory]
  [InlineData(0, 20, 20)]
  [InlineData(1, 500, 50)]
  [InlineData(3, 10, 10)]
  public async Task PageSizeIsCappedAtFifty(int _, int requested, int expected)
  {
    _users.ListAsync(null, null, 1, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(new PagedResult<UserSummaryDto>());

    await new GetUsersQueryHandler(_users).Handle(new GetUsersQuery(null, null, 1, requested), default);

    await _users.Received(1).ListAsync(null, null, 1, expected, Arg.Any<CancellationToken>());
  }

  [Fact]
  public async Task BlankSearchAndRoleAreDropped()
  {
    _users.ListAsync(null, null, 1, 20, Arg.Any<CancellationToken>()).Returns(new PagedResult<UserSummaryDto>());

    await new GetUsersQueryHandler(_users).Handle(new GetUsersQuery("  ", "", 1, 20), default);

    await _users.Received(1).ListAsync(null, null, 1, 20, Arg.Any<CancellationToken>());
  }

  [Theory]
  [InlineData(new string[0], false)]
  [InlineData(new[] { "Vendor", "Customer" }, true)]
  [InlineData(new[] { "Admin" }, true)]
  [InlineData(new[] { "Vendor", "Vendor" }, false)]
  [InlineData(new[] { "Vendor", "vendor" }, false)]
  [InlineData(new[] { "Superuser" }, false)]
  [InlineData(new[] { "admin" }, false)]
  [InlineData(new[] { "Customer", "Nope" }, false)]
  public void SetRolesValidation(string[] roles, bool valid) =>
    new SetUserRolesCommandValidator().Validate(new SetUserRolesCommand(_target, roles)).IsValid.Should().Be(valid);

  [Fact]
  public void NullRolesAreInvalid() =>
    new SetUserRolesCommandValidator().Validate(new SetUserRolesCommand(_target, null!)).IsValid.Should().BeFalse();

  [Theory]
  [InlineData(null, null, 1, 20, true)]
  [InlineData("bob", "Vendor", 2, 50, true)]
  [InlineData(null, "Nope", 1, 20, false)]
  [InlineData(null, null, 0, 20, false)]
  [InlineData(null, null, 1, 0, false)]
  public void ListValidation(string? search, string? role, int page, int size, bool valid) =>
    new GetUsersQueryValidator().Validate(new GetUsersQuery(search, role, page, size)).IsValid.Should().Be(valid);
}
