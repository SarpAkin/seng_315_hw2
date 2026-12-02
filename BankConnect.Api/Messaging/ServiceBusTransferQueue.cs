using Azure.Messaging.ServiceBus;
using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using System.Text.Json;

namespace BankConnect.Api.Messaging;

public class ServiceBusTransferQueue : ITransferRequestPublisher, IAsyncDisposable
{
    private readonly ServiceBusClient _client;
    private readonly ServiceBusSender _sender;

    public ServiceBusTransferQueue(IConfiguration config)
    {
        _client = new ServiceBusClient(config["ServiceBus:ConnectionString"]);
        _sender = _client.CreateSender(config["ServiceBus:TransferQueueName"]);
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

    public async ValueTask DisposeAsync()
    {
        await _sender.DisposeAsync();
        await _client.DisposeAsync();
    }
}