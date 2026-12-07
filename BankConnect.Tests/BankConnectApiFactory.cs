using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BankConnect.Tests;

/// <summary>
/// Integration-test host configured to use the in-memory repository stubs, so the suite never
/// requires a MariaDB instance. The production wiring is covered by <c>AddBankConnectData</c>.
/// </summary>
public sealed class BankConnectApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Data:UseInMemoryStubs", "true");
        builder.UseSetting("Messaging:UseInMemoryStubs", "true");
        builder.UseSetting("Auth:Jwt:Issuer", "BankConnect.Tests");
        builder.UseSetting("Auth:Jwt:Audience", "BankConnect.Tests.Spa");
        builder.UseSetting("Auth:Jwt:SigningKey", "integration-test-signing-key-32-bytes-minimum");
        builder.UseSetting("Auth:Jwt:AccessTokenMinutes", "60");
    }
}
