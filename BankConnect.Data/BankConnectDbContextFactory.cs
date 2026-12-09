using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BankConnect.Data;

/// <summary>
/// Supported relational database providers for the BankConnect data layer.
/// </summary>
public enum BankConnectDatabaseProvider
{
    MariaDb,
    SqlServer
}

/// <summary>
/// Design-time factory used by <c>dotnet ef</c> and single provider-configuration point for the
/// API registration and the seeder. The design-time entry point never opens a connection when
/// generating migrations, so the fallback only needs to be a syntactically valid MariaDB connection
/// string.
/// </summary>
public sealed class BankConnectDbContextFactory : IDesignTimeDbContextFactory<BankConnectDbContext>
{
    private const string DesignTimeFallbackConnectionString =
        "Server=localhost;Port=3306;Database=bankconnect;User=bankconnect;Password=bankconnect";

    public static BankConnectDatabaseProvider ParseProvider(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            string.Equals(value, "MariaDb", StringComparison.OrdinalIgnoreCase))
        {
            return BankConnectDatabaseProvider.MariaDb;
        }

        if (string.Equals(value, "SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            return BankConnectDatabaseProvider.SqlServer;
        }

        throw new InvalidOperationException(
            $"Unsupported Data:Provider '{value}'. Use 'MariaDb' or 'SqlServer'.");
    }

    internal static void Configure(
        DbContextOptionsBuilder options,
        string connectionString,
        BankConnectDatabaseProvider provider)
    {
        if (provider == BankConnectDatabaseProvider.SqlServer)
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.EnableRetryOnFailure();
                sql.CommandTimeout(BankConnectDataDefaults.CommandTimeoutSeconds);
            });
        }
        else
        {
            options.UseMySql(
                connectionString,
                BankConnectDataDefaults.ServerVersion,
                mysql =>
                {
                    mysql.EnableRetryOnFailure();
                    mysql.CommandTimeout(BankConnectDataDefaults.CommandTimeoutSeconds);
                });
        }
    }

    public static BankConnectDbContext CreateDbContext(
        string connectionString,
        BankConnectDatabaseProvider provider)
    {
        var options = new DbContextOptionsBuilder<BankConnectDbContext>();
        Configure(options, connectionString, provider);
        return new BankConnectDbContext(options.Options);
    }

    public BankConnectDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(BankConnectDataDefaults.ConnectionStringEnvironmentVariable);

        if (string.IsNullOrWhiteSpace(connectionString) ||
            connectionString.StartsWith(BankConnectDataDefaults.PlaceholderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            connectionString = DesignTimeFallbackConnectionString;
        }

        return CreateDbContext(connectionString, BankConnectDatabaseProvider.MariaDb);
    }
}
