using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BankConnect.Data;

/// <summary>
/// Design-time factory used by <c>dotnet ef</c>. It never opens a connection when generating
/// migrations, so the fallback only needs to be a syntactically valid MariaDB connection string.
/// </summary>
public sealed class BankConnectDbContextFactory : IDesignTimeDbContextFactory<BankConnectDbContext>
{
    private const string DesignTimeFallbackConnectionString =
        "Server=localhost;Port=3306;Database=bankconnect;User=bankconnect;Password=bankconnect";

    public BankConnectDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(BankConnectDataDefaults.ConnectionStringEnvironmentVariable);

        if (string.IsNullOrWhiteSpace(connectionString) ||
            connectionString.StartsWith(BankConnectDataDefaults.PlaceholderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            connectionString = DesignTimeFallbackConnectionString;
        }

        var options = new DbContextOptionsBuilder<BankConnectDbContext>()
            .UseMySql(
                connectionString,
                BankConnectDataDefaults.ServerVersion,
                mysql => mysql.EnableRetryOnFailure())
            .Options;

        return new BankConnectDbContext(options);
    }
}
