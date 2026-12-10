using System.Net;
using System.Net.Sockets;
using System.Text;
using AwesomeAssertions;
using FStore.Order.Application.Notifications;
using Microsoft.Extensions.Options;

namespace FStore.Order.UnitTests.Notifications;

/// <summary>Talks to a minimal in-process SMTP server, so the real <see cref="SmtpEmailSender"/> code path runs.</summary>
public class SmtpEmailSenderTests
{
  private sealed class FakeSmtpServer : IAsyncDisposable
  {
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;
    public string Received { get; private set; } = string.Empty;
    public string? RejectWith { get; init; }
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public FakeSmtpServer()
    {
      _listener.Start();
      _loop = Task.Run(Serve);
    }

    private async Task Serve()
    {
      try
      {
        using var client = await _listener.AcceptTcpClientAsync(_cts.Token);
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII);
        using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
        await writer.WriteLineAsync("220 fake ready");
        var inData = false;
        var body = new StringBuilder();
        while (await reader.ReadLineAsync(_cts.Token) is { } line)
        {
          if (inData)
          {
            if (line == ".") { inData = false; Received = body.ToString(); await writer.WriteLineAsync("250 queued"); }
            else body.AppendLine(line);
            continue;
          }
          var cmd = line.Split(' ')[0].ToUpperInvariant();
          switch (cmd)
          {
            case "EHLO": case "HELO": await writer.WriteLineAsync("250 hello"); break;
            case "MAIL": case "RCPT": await writer.WriteLineAsync(RejectWith ?? "250 ok"); break;
            case "DATA": await writer.WriteLineAsync("354 go"); inData = true; break;
            case "QUIT": await writer.WriteLineAsync("221 bye"); return;
            default: await writer.WriteLineAsync("250 ok"); break;
          }
        }
      }
      catch (OperationCanceledException) { }
      catch (IOException) { }
    }

    public async ValueTask DisposeAsync()
    {
      _cts.Cancel();
      _listener.Stop();
      try { await _loop; } catch { /* the server is going away */ }
    }
  }

  private static SmtpEmailSender SenderFor(int port) => new(Options.Create(new EmailOptions
  {
    Enabled = true, Host = "127.0.0.1", Port = port, From = "shop@example.test", UseTls = false
  }));

  private static readonly EmailMessage Message =
    new("mary@example.test", "Mary Jane", "Your FStore order #ABC is confirmed", "plain body", "<p>html body</p>");

  [Fact]
  public async Task SendsAMultipartMessageToTheRelay()
  {
    await using var server = new FakeSmtpServer();

    await SenderFor(server.Port).SendAsync(Message);

    server.Received.Should().Contain("Subject: Your FStore order #ABC is confirmed")
      .And.Contain("mary@example.test").And.Contain("shop@example.test")
      .And.Contain("plain body").And.Contain("html body");
  }

  [Fact]
  public async Task ARelayThatRejectsTheRecipientMakesSendThrowSoTheConsumerIsRetried()
  {
    await using var server = new FakeSmtpServer { RejectWith = "550 no such user" };

    var act = () => SenderFor(server.Port).SendAsync(Message);

    await act.Should().ThrowAsync<System.Net.Mail.SmtpException>();
  }
}
