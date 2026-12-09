namespace FStore.EventBus;

/// <summary>RabbitMQ connection, read from <c>ConnectionStrings:RabbitMq</c> (an amqp:// or rabbitmq:// URI).</summary>
public sealed class RabbitMqOptions
{
  public string ConnectionString { get; set; } = string.Empty;

  public static bool IsValid(RabbitMqOptions o) =>
    Uri.TryCreate(o.ConnectionString, UriKind.Absolute, out var uri)
    && (uri.Scheme is "amqp" or "amqps" or "rabbitmq")
    && !string.IsNullOrWhiteSpace(uri.Host);
}
