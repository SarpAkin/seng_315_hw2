using Azure.Messaging.ServiceBus;
using BankConnect.Abstractions.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BankConnect.Api.Messaging;

/// <summary>
/// Registers the Azure Service Bus producer and consumer. Call this only when the messaging stub is
/// not enabled; configuration is validated at startup so a placeholder connection string fails fast.
/// </summary>
public static class MessagingServiceCollectionExtensions
{
    public static IServiceCollection AddServiceBusTransferMessaging(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<ServiceBusOptions>()
            .Bind(configuration.GetSection(ServiceBusOptions.SectionName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ConnectionString) &&
                           !options.ConnectionString.StartsWith(ServiceBusOptions.PlaceholderPrefix, StringComparison.OrdinalIgnoreCase),
                "ServiceBus:ConnectionString is missing or still contains the placeholder value. " +
                "Supply a real Azure Service Bus connection string through ServiceBus__ConnectionString, or set " +
                "Messaging__UseInMemoryStubs=true to use the logging publisher stub.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.TransferQueueName),
                "ServiceBus:TransferQueueName is not configured. Supply a queue name through " +
                "ServiceBus__TransferQueueName.")
            .ValidateOnStart();

        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<ServiceBusOptions>>().Value;
            return new ServiceBusClient(options.ConnectionString);
        });

        services.AddSingleton(sp =>
        {
            var client = sp.GetRequiredService<ServiceBusClient>();
            var options = sp.GetRequiredService<IOptions<ServiceBusOptions>>().Value;
            return client.CreateSender(options.TransferQueueName);
        });

        services.AddSingleton<ITransferRequestPublisher, ServiceBusTransferQueue>();
        services.AddHostedService<TransferConsumer>();

        return services;
    }
}
