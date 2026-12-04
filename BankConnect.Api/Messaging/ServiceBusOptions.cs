namespace BankConnect.Api.Messaging;

/// <summary>
/// Configuration for the Azure Service Bus messaging layer, bound from the <c>ServiceBus</c> section.
/// </summary>
public sealed class ServiceBusOptions
{
    public const string SectionName = "ServiceBus";
    public const string PlaceholderPrefix = "PLACEHOLDER_";

    /// <summary>
    /// Azure Service Bus connection string used by both the producer and the consumer.
    /// </summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>
    /// Name of the queue that carries <c>TransferRequestMessage</c> commands.
    /// </summary>
    public string TransferQueueName { get; set; } = string.Empty;
}
