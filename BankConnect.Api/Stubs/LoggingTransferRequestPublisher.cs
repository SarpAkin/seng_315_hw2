using System.Collections.Concurrent;
using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;

namespace BankConnect.Api.Stubs;

/// <summary>
/// Fake in-memory publisher stub that logs outgoing <see cref="TransferRequestMessage"/> messages
/// and records them in memory so automated tests can assert published messages.
/// </summary>
public class LoggingTransferRequestPublisher : ITransferRequestPublisher
{
    private readonly ILogger<LoggingTransferRequestPublisher> _logger;
    private readonly ConcurrentQueue<TransferRequestMessage> _publishedMessages = new();

    public LoggingTransferRequestPublisher(ILogger<LoggingTransferRequestPublisher> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Exposes messages published during the current process lifetime for verification in tests.
    /// </summary>
    public IReadOnlyCollection<TransferRequestMessage> PublishedMessages => _publishedMessages;

    public Task PublishAsync(TransferRequestMessage msg, CancellationToken ct = default)
    {
        _publishedMessages.Enqueue(msg);

        _logger.LogInformation(
            "[STUB ServiceBus Publisher] Published TransferRequestMessage: TransactionId={TransactionId}, IdempotencyKey={IdempotencyKey}, From={FromIban}, To={ToIban}, Amount={Amount} {Currency}, CorrelationId={CorrelationId}",
            msg.TransactionId,
            msg.IdempotencyKey,
            msg.FromIban,
            msg.ToIban,
            msg.Amount,
            msg.Currency,
            msg.CorrelationId);

        return Task.CompletedTask;
    }
}

