using AwesomeAssertions;
using FStore.Common.Exceptions;
using FStore.EventBus.Events;
using FStore.Order.Application.Consumers.Email;
using FStore.Order.Application.Notifications;
using FStore.Order.Domain.Entities;
using FStore.Order.Domain.Enums;
using FStore.Order.Infrastructure.Data;
using FStore.Order.UnitTests.TestHelpers;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FStore.Order.UnitTests.Notifications;

public class OrderEmailTests
{
  private sealed class RecordingSender : IEmailSender
  {
    public List<EmailMessage> Sent { get; } = new();
    public Func<EmailMessage, Task>? OnSend { get; set; }

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
      if (OnSend is not null) await OnSend(message);
      Sent.Add(message);
    }
  }

  private static readonly UserContact Contact = new("mary@example.test", "Mary <Jane>");

  private static IUserDirectory DirectoryReturning(UserContact? contact)
  {
    var dir = Substitute.For<IUserDirectory>();
    dir.GetContactAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(contact);
    return dir;
  }

  private static async Task<OrderEntity> Seed(OrderDbContext db, OrderStatus target, string? reason = null)
  {
    var order = new OrderEntity { UserId = Guid.NewGuid(), ShippingAddress = "1 <Main> St" };
    order.AddItem(Guid.NewGuid(), "Court <b>Classic</b>", 59.5m, 2);
    order.AddItem(Guid.NewGuid(), "Socks", 5m, 1);
    switch (target)
    {
      case OrderStatus.StockReserved: order.MarkAsStockReserved(); break;
      case OrderStatus.Paid: order.MarkAsStockReserved(); order.MarkAsPaid(); break;
      case OrderStatus.Shipped: order.MarkAsStockReserved(); order.MarkAsPaid(); order.MarkAsShipped(); break;
      case OrderStatus.Delivered: order.MarkAsStockReserved(); order.MarkAsPaid(); order.MarkAsShipped(); order.MarkAsDelivered(); break;
      case OrderStatus.Cancelled: order.MarkAsCancelled(reason ?? "payment declined"); break;
    }
    db.Orders.Add(order);
    await db.SaveChangesAsync();
    return order;
  }

  private static OrderEmailNotifier Notifier(OrderDbContext db, IEmailSender sender, IUserDirectory dir)
    => new(db, dir, sender, NullLogger<OrderEmailNotifier>.Instance);

  [Theory]
  [InlineData(OrderEmailKind.Paid, OrderStatus.Paid, "is confirmed")]
  [InlineData(OrderEmailKind.Shipped, OrderStatus.Shipped, "has shipped")]
  [InlineData(OrderEmailKind.Delivered, OrderStatus.Delivered, "was delivered")]
  [InlineData(OrderEmailKind.Cancelled, OrderStatus.Cancelled, "was cancelled")]
  public async Task EachKindSendsOneMessageWithTheOrderIdItemsAndTotal(OrderEmailKind kind, OrderStatus status, string subjectPart)
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, status);
    var sender = new RecordingSender();

    await Notifier(db, sender, DirectoryReturning(Contact)).NotifyAsync(order.Id, kind, default);

    var mail = sender.Sent.Should().ContainSingle().Subject;
    mail.To.Should().Be("mary@example.test");
    mail.Subject.Should().Contain(subjectPart).And.Contain(OrderEmailTemplates.ShortId(order.Id));
    mail.TextBody.Should().Contain("Court <b>Classic</b> x 2 - $119.00").And.Contain("Total: $124.00");
    (await db.EmailLogs.CountAsync(l => l.OrderId == order.Id && l.Kind == kind.ToString())).Should().Be(1);
  }

  [Fact]
  public async Task ACancellationEmailCarriesTheReasonAndUserTextIsHtmlEncoded()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, OrderStatus.Cancelled, "Payment declined <script>");
    var sender = new RecordingSender();

    await Notifier(db, sender, DirectoryReturning(Contact)).NotifyAsync(order.Id, OrderEmailKind.Cancelled, default);

    var mail = sender.Sent.Single();
    mail.TextBody.Should().Contain("Reason: Payment declined <script>");
    mail.HtmlBody.Should().Contain("Payment declined &lt;script&gt;")
      .And.Contain("Court &lt;b&gt;Classic&lt;/b&gt;")
      .And.Contain("Mary &lt;Jane&gt;")
      .And.NotContain("<script>");
  }

  [Fact]
  public async Task ARedeliveryAfterTheLogWasCommittedIsSuppressed()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, OrderStatus.Shipped);
    var sender = new RecordingSender();
    var notifier = Notifier(db, sender, DirectoryReturning(Contact));

    await notifier.NotifyAsync(order.Id, OrderEmailKind.Shipped, default);
    await notifier.NotifyAsync(order.Id, OrderEmailKind.Shipped, default);

    sender.Sent.Should().HaveCount(1);
  }

  [Fact]
  public async Task TheDocumentedDuplicateWindow_RelayAcceptedButTheLogNeverCommitted_SendsAgainOnRetry()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, OrderStatus.Shipped);
    var sender = new RecordingSender();
    using var cts = new CancellationTokenSource();
    // The relay accepts the message, then the consumer is cancelled before the EmailLog row is saved.
    sender.OnSend = _ => Task.CompletedTask;
    var notifier = Notifier(db, new CancelAfterSend(sender, cts), DirectoryReturning(Contact));

    var act = () => notifier.NotifyAsync(order.Id, OrderEmailKind.Shipped, cts.Token);
    await act.Should().ThrowAsync<OperationCanceledException>();
    sender.Sent.Should().HaveCount(1);
    (await db.EmailLogs.CountAsync()).Should().Be(0);

    // The redelivery finds no log row, so the customer gets a second message. At-least-once, not exactly-once.
    await Notifier(db, sender, DirectoryReturning(Contact)).NotifyAsync(order.Id, OrderEmailKind.Shipped, default);
    sender.Sent.Should().HaveCount(2);
  }

  private sealed class CancelAfterSend(IEmailSender inner, CancellationTokenSource cts) : IEmailSender
  {
    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
      await inner.SendAsync(message, CancellationToken.None);
      cts.Cancel();
    }
  }

  [Fact]
  public async Task AFailingSenderThrowsWritesNoLogAndLeavesTheOrderAlone()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, OrderStatus.Paid);
    var sender = new RecordingSender { OnSend = _ => throw new InvalidOperationException("smtp down") };

    var act = () => Notifier(db, sender, DirectoryReturning(Contact)).NotifyAsync(order.Id, OrderEmailKind.Paid, default);

    await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("smtp down");
    (await db.EmailLogs.CountAsync()).Should().Be(0);
    (await db.Orders.AsNoTracking().SingleAsync()).Status.Should().Be(OrderStatus.Paid);
  }

  [Fact]
  public async Task AnUnknownRecipientSkipsTheEmailWithoutThrowing()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, OrderStatus.Paid);
    var sender = new RecordingSender();

    await Notifier(db, sender, DirectoryReturning(null)).NotifyAsync(order.Id, OrderEmailKind.Paid, default);

    sender.Sent.Should().BeEmpty();
    (await db.EmailLogs.CountAsync()).Should().Be(0);
  }

  [Fact]
  public async Task AnUnavailableIdentityPropagatesSoTheMessageIsRetried()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, OrderStatus.Paid);
    var dir = Substitute.For<IUserDirectory>();
    dir.GetContactAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
      .Returns<UserContact?>(_ => throw new ServiceUnavailableException("down"));

    var act = () => Notifier(db, new RecordingSender(), dir).NotifyAsync(order.Id, OrderEmailKind.Paid, default);

    await act.Should().ThrowAsync<ServiceUnavailableException>();
  }

  [Fact]
  public async Task AnUnknownOrderIsSkipped()
  {
    using var db = InMemoryDbContextFactory.Create();
    var sender = new RecordingSender();

    await Notifier(db, sender, DirectoryReturning(Contact)).NotifyAsync(Guid.NewGuid(), OrderEmailKind.Paid, default);

    sender.Sent.Should().BeEmpty();
  }

  [Theory]
  [InlineData(OrderStatus.Pending)]
  [InlineData(OrderStatus.StockReserved)]
  public async Task APaidEmailWaitsForTheSagaToSavePaid(OrderStatus status)
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, status);
    var sender = new RecordingSender();

    var act = () => Notifier(db, sender, DirectoryReturning(Contact)).NotifyAsync(order.Id, OrderEmailKind.Paid, default);

    await act.Should().ThrowAsync<OrderNotReadyException>();
    sender.Sent.Should().BeEmpty();
  }

  [Fact]
  public async Task APaidEmailIsSkippedForACancelledOrder()
  {
    using var db = InMemoryDbContextFactory.Create();
    var order = await Seed(db, OrderStatus.Cancelled);
    var sender = new RecordingSender();

    await Notifier(db, sender, DirectoryReturning(Contact)).NotifyAsync(order.Id, OrderEmailKind.Paid, default);

    sender.Sent.Should().BeEmpty();
  }

  [Fact]
  public async Task TheConsumersMapEachEventToItsEmailAndIgnoreAFailedPayment()
  {
    using var db = InMemoryDbContextFactory.Create();
    var paid = await Seed(db, OrderStatus.Paid);
    var shipped = await Seed(db, OrderStatus.Shipped);
    var delivered = await Seed(db, OrderStatus.Delivered);
    var cancelled = await Seed(db, OrderStatus.Cancelled);
    var sender = new RecordingSender();
    var notifier = Notifier(db, sender, DirectoryReturning(Contact));

    static ConsumeContext<T> Ctx<T>(T message) where T : class
    {
      var c = Substitute.For<ConsumeContext<T>>();
      c.Message.Returns(message);
      c.CancellationToken.Returns(CancellationToken.None);
      return c;
    }

    await new OrderPaidEmailConsumer(notifier).Consume(Ctx(new PaymentProcessedEvent { OrderId = paid.Id, IsSuccessful = false }));
    sender.Sent.Should().BeEmpty();

    await new OrderPaidEmailConsumer(notifier).Consume(Ctx(new PaymentProcessedEvent { OrderId = paid.Id, IsSuccessful = true }));
    await new OrderShippedEmailConsumer(notifier).Consume(Ctx(new OrderShippedEvent { OrderId = shipped.Id }));
    await new OrderDeliveredEmailConsumer(notifier).Consume(Ctx(new OrderDeliveredEvent { OrderId = delivered.Id }));
    await new OrderCancelledEmailConsumer(notifier).Consume(Ctx(new OrderCancelledEvent { OrderId = cancelled.Id }));

    sender.Sent.Select(m => m.Subject).Should().SatisfyRespectively(
      s => s.Should().Contain("is confirmed"),
      s => s.Should().Contain("has shipped"),
      s => s.Should().Contain("was delivered"),
      s => s.Should().Contain("was cancelled"));
  }

  [Fact]
  public void OptionsAreValidOnlyWhenEnabledWithAHostPortAndFromAddress()
  {
    EmailOptions.IsValid(new EmailOptions { Enabled = false }).Should().BeTrue();

    var good = new EmailOptions { Enabled = true, Host = "smtp.example.test", Port = 587, From = "shop@example.test" };
    EmailOptions.IsValid(good).Should().BeTrue();

    EmailOptions.IsValid(new EmailOptions { Enabled = true, Host = "", Port = 587, From = "shop@example.test" }).Should().BeFalse();
    EmailOptions.IsValid(new EmailOptions { Enabled = true, Host = "h", Port = 0, From = "shop@example.test" }).Should().BeFalse();
    EmailOptions.IsValid(new EmailOptions { Enabled = true, Host = "h", Port = 70000, From = "shop@example.test" }).Should().BeFalse();
    EmailOptions.IsValid(new EmailOptions { Enabled = true, Host = "h", Port = 25, From = "not an address" }).Should().BeFalse();
    EmailOptions.IsValid(new EmailOptions { Enabled = true, Host = "h", Port = 25, From = "shop@example.test", Username = "u" }).Should().BeFalse();
  }

  [Fact]
  public void CredentialsRequireTlsButAnonymousRelayCanDisableIt()
  {
    EmailOptions.IsValid(new EmailOptions
    {
      Enabled = true,
      Host = "smtp.example.test",
      Port = 25,
      From = "shop@example.test",
      UseTls = false
    }).Should().BeTrue();

    EmailOptions.IsValid(new EmailOptions
    {
      Enabled = true,
      Host = "smtp.example.test",
      Port = 587,
      From = "shop@example.test",
      Username = "user",
      Password = "secret",
      UseTls = false
    }).Should().BeFalse();

    EmailOptions.IsValid(new EmailOptions
    {
      Enabled = false,
      Username = "user",
      Password = "secret",
      UseTls = false
    }).Should().BeFalse();
  }
}
