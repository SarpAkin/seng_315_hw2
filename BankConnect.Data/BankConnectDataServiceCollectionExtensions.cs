using BankConnect.Abstractions.Interfaces;
using BankConnect.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BankConnect.Data;

/// <summary>
/// Registers the EF Core data layer against MariaDB or Azure SQL. Call this when the API is not
/// running with the in-memory stub switch enabled.
/// </summary>
public static class BankConnectDataServiceCollectionExtensions
{
    public static IServiceCollection AddBankConnectData(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(BankConnectDataDefaults.ConnectionStringName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Connection string 'ConnectionStrings:DefaultConnection' is not configured. " +
                "Supply it through ConnectionStrings__DefaultConnection, or set Data:UseInMemoryStubs=true " +
                "to run against the in-memory stubs.");
        }

        if (connectionString.StartsWith(BankConnectDataDefaults.PlaceholderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Connection string 'ConnectionStrings:DefaultConnection' still contains the placeholder value. " +
                "Supply a real MariaDB or Azure SQL connection string through ConnectionStrings__DefaultConnection, or set " +
                "Data:UseInMemoryStubs=true to run against the in-memory stubs.");
        }

        var provider = BankConnectDbContextFactory.ParseProvider(configuration["Data:Provider"]);

        services.AddDbContext<BankConnectDbContext>(options =>
            BankConnectDbContextFactory.Configure(options, connectionString, provider));

        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<ICustomerCredentialRepository, CustomerCredentialRepository>();
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<ITransactionRepository, TransactionRepository>();

        return services;
    }
}
