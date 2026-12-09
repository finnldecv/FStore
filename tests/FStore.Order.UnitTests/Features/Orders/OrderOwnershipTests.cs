using AwesomeAssertions;
using FStore.Common.Exceptions;
using FStore.EventBus;
using FStore.EventBus.Events;
using FStore.Order.Application.Features.Orders;
using FStore.Order.Application.Features.Orders.Commands.CancelOrder;
using FStore.Order.Application.Features.Orders.Queries.GetOrderById;
using FStore.Order.Application.Features.Orders.Queries.GetOrdersByUser;
using FStore.Order.Domain.Entities;
using FStore.Order.Domain.Enums;
using FStore.Order.Infrastructure.Data;
using FStore.Order.UnitTests.TestHelpers;
using NSubstitute;

namespace FStore.Order.UnitTests.Features.Orders;

public class OrderOwnershipTests
{
  private static async Task<OrderEntity> AddOrder(OrderDbContext db, Guid ownerId)
  {
    var order = new OrderEntity { UserId = ownerId, ShippingAddress = "1 Main St" };
    order.AddItem(Guid.NewGuid(), "Laptop", 100m, 1);
    db.Orders.Add(order);
    await db.SaveChangesAsync();
    return order;
  }

  [Fact]
  public async Task OwnerCanGetTheirOrder()
  {
    using var db = InMemoryDbContextFactory.Create();
    var owner = Guid.NewGuid();
    var order = await AddOrder(db, owner);

    var result = await new GetOrderByIdQueryHandler(db)
      .Handle(new GetOrderByIdQuery(order.Id, new Requester(owner, false)), CancellationToken.None);

    result.Should().NotBeNull();
    result!.Id.Should().Be(order.Id);
  }

  [Fact]
  public async Task AnotherUserGetsNotFoundForSomeoneElsesOrder()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await AddOrder(db, Guid.NewGuid());

    var act = () => new GetOrderByIdQueryHandler(db)
      .Handle(new GetOrderByIdQuery(order.Id, new Requester(Guid.NewGuid(), false)), CancellationToken.None);

    await act.Should().ThrowAsync<NotFoundException>();
  }

  [Fact]
  public async Task AdminCanGetAnyOrder()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await AddOrder(db, Guid.NewGuid());

    var result = await new GetOrderByIdQueryHandler(db)
      .Handle(new GetOrderByIdQuery(order.Id, new Requester(Guid.NewGuid(), true)), CancellationToken.None);

    result.Should().NotBeNull();
  }

  [Fact]
  public async Task AnotherUserCannotCancelSomeoneElsesOrder()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await AddOrder(db, Guid.NewGuid());
    var eventBus = Substitute.For<IEventBus>();

    var act = () => new CancelOrderCommandHandler(db, eventBus)
      .Handle(new CancelOrderCommand(order.Id, "x", new Requester(Guid.NewGuid(), false)), CancellationToken.None);

    await act.Should().ThrowAsync<NotFoundException>();
    (await db.Orders.FindAsync(order.Id))!.Status.Should().Be(OrderStatus.Pending);
    await eventBus.DidNotReceiveWithAnyArgs().PublishAsync<OrderCancelledEvent>(default!, default);
  }

  [Fact]
  public async Task OwnerAndAdminCanCancel()
  {
    using var db = InMemoryDbContextFactory.Create();
    var owner = Guid.NewGuid();
    var mine = await AddOrder(db, owner);
    var theirs = await AddOrder(db, Guid.NewGuid());
    var handler = new CancelOrderCommandHandler(db, Substitute.For<IEventBus>());

    (await handler.Handle(new CancelOrderCommand(mine.Id, "x", new Requester(owner, false)), CancellationToken.None))
      .Should().BeTrue();
    (await handler.Handle(new CancelOrderCommand(theirs.Id, "x", new Requester(Guid.NewGuid(), true)), CancellationToken.None))
      .Should().BeTrue();
  }

  [Fact]
  public async Task TheSagaCancelsWithoutARequester()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await AddOrder(db, Guid.NewGuid());

    var result = await new CancelOrderCommandHandler(db, Substitute.For<IEventBus>())
      .Handle(new CancelOrderCommand(order.Id, "Payment declined"), CancellationToken.None);

    result.Should().BeTrue();
  }

  [Fact]
  public async Task GetMineReturnsOnlyTheCallersOrders()
  {
    using var db = InMemoryDbContextFactory.Create();
    var me = Guid.NewGuid();
    await AddOrder(db, me);
    await AddOrder(db, me);
    await AddOrder(db, Guid.NewGuid());

    var result = await new GetOrdersByUserQueryHandler(db)
      .Handle(new GetOrdersByUserQuery(me), CancellationToken.None);

    result.Should().HaveCount(2).And.OnlyContain(o => o.UserId == me);
  }
}
