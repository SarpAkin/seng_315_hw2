namespace BankConnect.Abstractions;

/// <summary>
/// Shared demo-only credentials. This is not a production secret: it exists so the seeder,
/// in-memory stubs, tests, and documentation all agree on the same demo password.
/// </summary>
public static class DemoCredentials
{
    /// <summary>
    /// Password shared by the seeded demo customers.
    /// </summary>
    public const string DemoPassword = "Demo1234!";
}
