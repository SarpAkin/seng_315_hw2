using Azure.Messaging.ServiceBus;
using BankConnect.Abstractions.Models;
using BankConnect.Data; // DbContext farklı bir namespace altındaysa burayı güncelle
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace BankConnect.Api.Messaging;

public class TransferConsumer : BackgroundService
{
    private readonly ServiceBusClient _client;
    private readonly IConfiguration _config;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TransferConsumer> _logger;
    private ServiceBusProcessor? _processor;

    public TransferConsumer(
        IConfiguration config,
        IServiceScopeFactory scopeFactory,
        ILogger<TransferConsumer> logger)
    {
        _config = config;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _client = new ServiceBusClient(config["ServiceBus:ConnectionString"]);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _processor = _client.CreateProcessor(
            _config["ServiceBus:TransferQueueName"],
            new ServiceBusProcessorOptions { AutoCompleteMessages = false });

        _processor.ProcessMessageAsync += HandleMessageAsync;
        _processor.ProcessErrorAsync += args =>
        {
            _logger.LogError(args.Exception, "Service Bus consumer hatası oluştu.");
            return Task.CompletedTask;
        };

        await _processor.StartProcessingAsync(stoppingToken);
    }

    private async Task HandleMessageAsync(ProcessMessageEventArgs args)
    {
        var body = args.Message.Body.ToString();
        var msg = JsonSerializer.Deserialize<TransferRequestMessage>(body);

        if (msg is null)
        {
            await args.CompleteMessageAsync(args.Message);
            return;
        }

        using var scope = _scopeFactory.CreateScope();
        // DİKKAT: BankConnectDbContext adını BankConnect.Data içindeki gerçek sınıf adıyla değiştir
        var db = scope.ServiceProvider.GetRequiredService<BankConnectDbContext>();

        if (db is null)
        {
            _logger.LogInformation(
                "InMemoryStubs aktif olduğu için DB güncellemesi atlandı. Consumer mesajı başarıyla aldı: TransactionId={TransactionId}, Amount={Amount}",
                msg.TransactionId,
                msg.Amount);
            await args.CompleteMessageAsync(args.Message);
            return;
        }
        var tx = await db.Transactions.FirstOrDefaultAsync(t => t.TransactionId == msg.TransactionId);
        var from = await db.Accounts.FirstOrDefaultAsync(a => a.Iban == msg.FromIban);
        var to = await db.Accounts.FirstOrDefaultAsync(a => a.Iban == msg.ToIban);

        if (tx is null || from is null || to is null || from.Balance < msg.Amount)
        {
            if (tx is not null)
            {
                tx.Status = "FAILED";
                tx.FailureReason = "Insufficient funds or account not found.";
                tx.UpdatedAt = DateTime.UtcNow;
            }
        }
        else
        {
            from.Balance -= msg.Amount;
            to.Balance += msg.Amount;
            tx.Status = "COMPLETED";
            tx.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync();
        await args.CompleteMessageAsync(args.Message);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_processor is not null)
        {
            await _processor.StopProcessingAsync(cancellationToken);
            await _processor.DisposeAsync();
        }
        await _client.DisposeAsync();
        await base.StopAsync(cancellationToken);
    }
}