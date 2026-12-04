using Azure.Messaging.ServiceBus;
using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace BankConnect.Api.Messaging;

/// <summary>
/// Hosted Azure Service Bus consumer that settles PENDING transfers through
/// <see cref="ITransactionRepository.SettlePendingAsync"/>. The shared <see cref="ServiceBusClient"/>
/// is owned by the DI container, so this class only disposes its own processor.
/// </summary>
public class TransferConsumer : BackgroundService
{
    private readonly ServiceBusClient _client;
    private readonly ServiceBusOptions _options;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TransferConsumer> _logger;
    private ServiceBusProcessor? _processor;

    public TransferConsumer(
        ServiceBusClient client,
        IOptions<ServiceBusOptions> options,
        IServiceScopeFactory scopeFactory,
        ILogger<TransferConsumer> logger)
    {
        _client = client;
        _options = options.Value;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _processor = _client.CreateProcessor(
            _options.TransferQueueName,
            new ServiceBusProcessorOptions { AutoCompleteMessages = false });

        _processor.ProcessMessageAsync += HandleMessageAsync;
        _processor.ProcessErrorAsync += ProcessErrorAsync;

        await _processor.StartProcessingAsync(stoppingToken);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal host shutdown.
        }
    }

    private Task ProcessErrorAsync(ProcessErrorEventArgs args)
    {
        _logger.LogError(
            args.Exception,
            "Service Bus consumer error. EntityPath={EntityPath}, ErrorSource={ErrorSource}, Identifier={Identifier}",
            args.EntityPath,
            args.ErrorSource,
            args.Identifier);

        return Task.CompletedTask;
    }

    private async Task HandleMessageAsync(ProcessMessageEventArgs args)
    {
        TransferRequestMessage? msg;
        try
        {
            msg = JsonSerializer.Deserialize<TransferRequestMessage>(args.Message.Body.ToString());
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(
                ex,
                "Discarding transfer message with an invalid payload. MessageId={MessageId}",
                args.Message.MessageId);
            await args.DeadLetterMessageAsync(
                args.Message,
                "InvalidPayload",
                "The message body could not be deserialized.",
                CancellationToken.None);
            return;
        }

        if (msg is null)
        {
            _logger.LogWarning(
                "Discarding transfer message with a null payload. MessageId={MessageId}",
                args.Message.MessageId);
            await args.DeadLetterMessageAsync(
                args.Message,
                "InvalidPayload",
                "The message body deserialized to null.",
                CancellationToken.None);
            return;
        }

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ITransactionRepository>();
            var settled = await repository.SettlePendingAsync(msg.TransactionId, args.CancellationToken);

            if (settled is null)
            {
                _logger.LogWarning(
                    "Transfer transaction was not found; dead-lettering message. TransactionId={TransactionId}, CorrelationId={CorrelationId}",
                    msg.TransactionId,
                    msg.CorrelationId);
                await args.DeadLetterMessageAsync(
                    args.Message,
                    "UnknownTransaction",
                    $"Transaction '{msg.TransactionId}' does not exist.",
                    CancellationToken.None);
                return;
            }

            if (string.Equals(settled.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation(
                    "Transfer settled. TransactionId={TransactionId}, CorrelationId={CorrelationId}",
                    msg.TransactionId,
                    msg.CorrelationId);
            }
            else if (string.Equals(settled.Status, "FAILED", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning(
                    "Transfer failed and will not be retried. TransactionId={TransactionId}, CorrelationId={CorrelationId}, FailureReason={FailureReason}",
                    msg.TransactionId,
                    msg.CorrelationId,
                    settled.FailureReason);
            }

            await args.CompleteMessageAsync(args.Message, args.CancellationToken);
        }
        catch (OperationCanceledException) when (args.CancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to settle transfer; abandoning message for retry. TransactionId={TransactionId}, CorrelationId={CorrelationId}",
                msg.TransactionId,
                msg.CorrelationId);

            await args.AbandonMessageAsync(args.Message, cancellationToken: CancellationToken.None);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_processor is not null)
        {
            await _processor.StopProcessingAsync(cancellationToken);
            await _processor.DisposeAsync();
        }

        await base.StopAsync(cancellationToken);
    }
}
