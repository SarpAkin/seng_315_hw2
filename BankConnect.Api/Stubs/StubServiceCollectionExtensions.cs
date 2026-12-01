using BankConnect.Abstractions.Interfaces;

namespace BankConnect.Api.Stubs;

public static class StubServiceCollectionExtensions
{
    /// <summary>
    /// Registers temporary in-memory repository stubs and the logging Service Bus publisher stub.
    /// Used only for tests and local development when <c>Data:UseInMemoryStubs</c> is enabled.
    /// </summary>
    public static IServiceCollection AddInMemoryStubs(this IServiceCollection services)
    {
        services.AddSingleton<ICustomerRepository, InMemoryCustomerRepository>();
        services.AddSingleton<IAccountRepository, InMemoryAccountRepository>();
        services.AddSingleton<ITransactionRepository, InMemoryTransactionRepository>();
        services.AddLoggingTransferPublisherStub();

        return services;
    }

    /// <summary>
    /// Registers the logging Service Bus publisher stub on its own. Used when the real EF Core data
    /// layer is active but the Messaging layer is still stubbed.
    /// </summary>
    public static IServiceCollection AddLoggingTransferPublisherStub(this IServiceCollection services)
    {
        services.AddSingleton<LoggingTransferRequestPublisher>();
        services.AddSingleton<ITransferRequestPublisher>(sp => sp.GetRequiredService<LoggingTransferRequestPublisher>());

        return services;
    }
}

