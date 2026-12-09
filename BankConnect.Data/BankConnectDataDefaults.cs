using Microsoft.EntityFrameworkCore;

namespace BankConnect.Data;

/// <summary>
/// Provider-specific defaults kept in one place so MariaDB details do not leak into repositories.
/// </summary>

internal static class BankConnectDataDefaults
{
    public const string ConnectionStringName = "DefaultConnection";

    public const string ConnectionStringEnvironmentVariable = "ConnectionStrings__" + ConnectionStringName;

    public const string PlaceholderPrefix = "PLACEHOLDER_";

    public const int CommandTimeoutSeconds = 300;

    public static ServerVersion ServerVersion { get; } = new MariaDbServerVersion(new Version(10, 11, 0));
}
