namespace BankConnect.Data;

/// <summary>
/// Records that a named seed step has completed against a database, so the seeder can skip its
/// idempotent demo-data lookups on subsequent runs.
/// </summary>
public class SeedHistory
{
    public string Name { get; set; } = string.Empty;

    public DateTime AppliedAt { get; set; }
}
