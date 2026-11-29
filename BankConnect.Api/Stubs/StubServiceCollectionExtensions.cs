using BankConnect.Abstractions.Interfaces;

namespace BankConnect.Api.Stubs;

public static class StubServiceCollectionExtensions
{
    /// <summary>
    /// Registers temporary in-memory repository stubs and the logging Service Bus publisher stub.
    /// Teammates can replace this single call in Program.cs with real EF Core and Azure Service Bus registrations.
    /// </summary>
    public static IServiceCollection AddInMemoryStubs(this IServiceCollection services)
    {
        services.AddSingleton<ICustomerRepository, InMemoryCustomerRepository>();
        services.AddSingleton<IAccountRepository, InMemoryAccountRepository>();
        services.AddSingleton<ITransactionRepository, InMemoryTransactionRepository>();
        services.AddSingleton<LoggingTransferRequestPublisher>();
        services.AddSingleton<ITransferRequestPublisher>(sp => sp.GetRequiredService<LoggingTransferRequestPublisher>());

        return services;
    }
}

