using AwesomeAssertions;
using FStore.Order.Domain.Entities;
using FStore.Order.Domain.Enums;

namespace FStore.Order.UnitTests.Domain;

public class OrderTests
{
    [Fact]
    public void NewOrderStartsInPendingStatus()
    {
        var order = new OrderEntity { UserId = Guid.NewGuid(), ShippingAddress = "X" };

        order.Status.Should().Be(OrderStatus.Pending);
        order.Items.Should().BeEmpty();
        order.TotalAmount.Should().Be(0);
    }

    [Fact]
    public void AddItemWithValidDataAddsToCollection()
    {
        var order = new OrderEntity { UserId = Guid.NewGuid(), ShippingAddress = "X" };

        order.AddItem(Guid.NewGuid(), "Laptop", 1499.99m, 2);

        order.Items.Should().HaveCount(1);
        order.Items.First().LineTotal.Should().Be(1499.99m * 2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AddItemWithInvalidQuantityThrows(int quantity)
    {
        var order = new OrderEntity { UserId = Guid.NewGuid(), ShippingAddress = "X" };

        var act = () => order.AddItem(Guid.NewGuid(), "X", 10m, quantity);

        act.Should().Throw<ArgumentException>();
    }

    private static OrderEntity NewOrder() =>
        new() { UserId = Guid.NewGuid(), ShippingAddress = "X" };

    private static OrderEntity InStatus(OrderStatus status)
    {
        var order = NewOrder();
        switch (status)
        {
            case OrderStatus.Pending:
                break;
            case OrderStatus.StockReserved:
                order.MarkAsStockReserved();
                break;
            case OrderStatus.Paid:
                order.MarkAsStockReserved();
                order.MarkAsPaid();
                break;
            case OrderStatus.Cancelled:
                order.MarkAsCancelled("reason");
                break;
            case OrderStatus.Shipped:
                order.MarkAsStockReserved();
                order.MarkAsPaid();
                order.MarkAsShipped();
                break;
            case OrderStatus.Delivered:
                order.MarkAsStockReserved();
                order.MarkAsPaid();
                order.MarkAsShipped();
                order.MarkAsDelivered();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status));
        }
        return order;
    }

    [Fact]
    public void MarkAsStockReservedFromPendingSucceeds()
    {
        var order = InStatus(OrderStatus.Pending);

        order.MarkAsStockReserved();

        order.Status.Should().Be(OrderStatus.StockReserved);
    }

    [Theory]
    [InlineData(OrderStatus.StockReserved)]
    [InlineData(OrderStatus.Paid)]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered)]
    public void MarkAsStockReservedFromOtherStatusThrows(OrderStatus from)
    {
        var order = InStatus(from);

        var act = () => order.MarkAsStockReserved();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void MarkAsPaidFromStockReservedSucceeds()
    {
        var order = InStatus(OrderStatus.StockReserved);

        order.MarkAsPaid();

        order.Status.Should().Be(OrderStatus.Paid);
    }

    [Theory]
    [InlineData(OrderStatus.Pending)]
    [InlineData(OrderStatus.Paid)]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered)]
    public void MarkAsPaidFromOtherStatusThrows(OrderStatus from)
    {
        var order = InStatus(from);

        var act = () => order.MarkAsPaid();

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(OrderStatus.Pending)]
    [InlineData(OrderStatus.StockReserved)]
    [InlineData(OrderStatus.Paid)]
    public void MarkAsCancelledFromActiveStatusSucceeds(OrderStatus from)
    {
        var order = InStatus(from);

        order.MarkAsCancelled("because");

        order.Status.Should().Be(OrderStatus.Cancelled);
        order.CancellationReason.Should().Be("because");
    }

    [Fact]
    public void MarkAsCancelledWhenAlreadyCancelledThrows()
    {
        var order = InStatus(OrderStatus.Cancelled);

        var act = () => order.MarkAsCancelled("again");

        act.Should().Throw<InvalidOperationException>().WithMessage("*already cancelled*");
    }

    [Theory]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered)]
    public void MarkAsCancelledAfterShippingThrows(OrderStatus from)
    {
        var order = InStatus(from);

        var act = () => order.MarkAsCancelled("reason");

        act.Should().Throw<InvalidOperationException>().WithMessage($"*{from}*");
    }

    [Fact]
    public void MarkAsShippedFromPaidSucceeds()
    {
        var order = InStatus(OrderStatus.Paid);

        order.MarkAsShipped();

        order.Status.Should().Be(OrderStatus.Shipped);
    }

    [Fact]
    public void MarkAsShippedFromLegacyConfirmedSucceeds()
    {
        var order = NewOrder();
        typeof(OrderEntity).GetProperty(nameof(OrderEntity.Status))!
            .SetValue(order, OrderStatus.Confirmed);

        order.MarkAsShipped();

        order.Status.Should().Be(OrderStatus.Shipped);
    }

    [Theory]
    [InlineData(OrderStatus.Pending)]
    [InlineData(OrderStatus.StockReserved)]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered)]
    public void MarkAsShippedFromOtherStatusThrows(OrderStatus from)
    {
        var order = InStatus(from);

        var act = () => order.MarkAsShipped();

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(OrderStatus.Pending)]
    [InlineData(OrderStatus.StockReserved)]
    [InlineData(OrderStatus.Paid)]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Delivered)]
    public void MarkAsDeliveredFromOtherThanShippedThrows(OrderStatus from)
    {
        var order = InStatus(from);

        var act = () => order.MarkAsDelivered();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void FullLifecycleHappyPathTransitionsCorrectly()
    {
        var order = NewOrder();

        order.Status.Should().Be(OrderStatus.Pending);
        order.MarkAsStockReserved();
        order.Status.Should().Be(OrderStatus.StockReserved);
        order.MarkAsPaid();
        order.Status.Should().Be(OrderStatus.Paid);
        order.MarkAsShipped();
        order.Status.Should().Be(OrderStatus.Shipped);
        order.MarkAsDelivered();
        order.Status.Should().Be(OrderStatus.Delivered);
    }

    [Fact]
    public void StatusEnumValuesAreStable()
    {
        ((int)OrderStatus.Pending).Should().Be(0);
        ((int)OrderStatus.Confirmed).Should().Be(1);
        ((int)OrderStatus.Cancelled).Should().Be(2);
        ((int)OrderStatus.Shipped).Should().Be(3);
        ((int)OrderStatus.Delivered).Should().Be(4);
        ((int)OrderStatus.StockReserved).Should().Be(5);
        ((int)OrderStatus.Paid).Should().Be(6);
    }
}
