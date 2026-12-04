using Azure.Messaging.ServiceBus;
using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using System.Text.Json;

namespace BankConnect.Api.Messaging;

/// <summary>
/// Azure Service Bus implementation of <see cref="ITransferRequestPublisher"/>. The shared
/// <see cref="ServiceBusSender"/> is owned by the DI container, so this class does not dispose it.
/// </summary>
public class ServiceBusTransferQueue : ITransferRequestPublisher
{
    private readonly ServiceBusSender _sender;

    public ServiceBusTransferQueue(ServiceBusSender sender)
    {
        _sender = sender;
    }

    public async Task PublishAsync(TransferRequestMessage msg, CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(msg);
        var sbMessage = new ServiceBusMessage(body)
        {
            MessageId = msg.TransactionId.ToString("D"),
            CorrelationId = msg.CorrelationId,
            ContentType = "application/json"
        };
        await _sender.SendMessageAsync(sbMessage, ct);
    }
}
