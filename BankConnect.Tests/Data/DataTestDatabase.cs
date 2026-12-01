using BankConnect.Data;
using Microsoft.EntityFrameworkCore;

namespace BankConnect.Tests.Data;

/// <summary>
/// Creates isolated EF Core InMemory contexts for the data-layer repository tests. Each call
/// produces a unique database name so tests never share state within the test process.
/// </summary>
internal static class DataTestDatabase
{
    public static DbContextOptions<BankConnectDbContext> CreateOptions()
    {
        return new DbContextOptionsBuilder<BankConnectDbContext>()
            .UseInMemoryDatabase($"BankConnectTests-{Guid.NewGuid():N}")
            .Options;
    }
}
