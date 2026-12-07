using BankConnect.Abstractions.Interfaces;

namespace BankConnect.Api.Stubs;

public static class StubServiceCollectionExtensions
{
    /// <summary>
    /// Registers temporary in-memory repository stubs. Used only for tests and local development
    /// when <c>Data:UseInMemoryStubs</c> is enabled. The publisher is registered separately by
    /// <c>Program.cs</c> so it is configured exactly once.
    /// </summary>
    public static IServiceCollection AddInMemoryStubs(this IServiceCollection services)
    {
        services.AddSingleton<ICustomerCredentialRepository, InMemoryCustomerCredentialRepository>();
        services.AddSingleton<ICustomerRepository, InMemoryCustomerRepository>();
        services.AddSingleton<IAccountRepository, InMemoryAccountRepository>();
        services.AddSingleton<ITransactionRepository, InMemoryTransactionRepository>();

        return services;
    }

    /// <summary>
    /// Registers the logging Service Bus publisher stub. Used when data stubs are active, or when the
    /// real EF Core data layer runs without Azure Service Bus (<c>Messaging:UseInMemoryStubs=true</c>).
    /// </summary>
    public static IServiceCollection AddLoggingTransferPublisherStub(this IServiceCollection services)
    {
        services.AddSingleton<LoggingTransferRequestPublisher>();
        services.AddSingleton<ITransferRequestPublisher>(sp => sp.GetRequiredService<LoggingTransferRequestPublisher>());

        return services;
    }
}

