using BankConnect.Abstractions;
using BankConnect.Abstractions.Models;
using BankConnect.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BankConnect.Seeder;

/// <summary>
/// Small idempotent seeding console. It applies the committed EF migrations and inserts a few
/// demo customers, accounts, and transactions using the Data layer directly.
/// </summary>
public static class Program
{
    private const string ConnectionStringEnvironmentVariable = "ConnectionStrings__DefaultConnection";

    private const string SeedMarkerName = "demo-data-v1";

    private static readonly Guid AdaCustomerId = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid GraceCustomerId = Guid.Parse("a0000000-0000-0000-0000-000000000002");

    private static readonly Guid AdaTryAccountId = Guid.Parse("b0000000-0000-0000-0000-000000000001");
    private static readonly Guid AdaUsdAccountId = Guid.Parse("b0000000-0000-0000-0000-000000000002");
    private static readonly Guid GraceTryAccountId = Guid.Parse("b0000000-0000-0000-0000-000000000003");
    private static readonly Guid GraceEurAccountId = Guid.Parse("b0000000-0000-0000-0000-000000000004");

    private static readonly Guid CompletedTransactionId = Guid.Parse("c0000000-0000-0000-0000-000000000001");
    private static readonly Guid PendingTransactionId = Guid.Parse("c0000000-0000-0000-0000-000000000002");
    private static readonly Guid FailedTransactionId = Guid.Parse("c0000000-0000-0000-0000-000000000003");

    public static async Task<int> Main()
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionStringEnvironmentVariable);

        if (string.IsNullOrWhiteSpace(connectionString)){
            Console.Error.WriteLine(
                $"Missing '{ConnectionStringEnvironmentVariable}'. Set it to a real database connection string before seeding, for example:");
            Console.Error.WriteLine(
                $"  {ConnectionStringEnvironmentVariable}=\"Server=localhost;Port=3306;Database=bankconnect;User=bankconnect;Password=bankconnect\" dotnet run --project BankConnect.Seeder");
            return 1;
        }

        if (connectionString.StartsWith("PLACEHOLDER_", StringComparison.OrdinalIgnoreCase)){
            Console.Error.WriteLine($"'{ConnectionStringEnvironmentVariable}' still contains the placeholder value. Supply a real database connection string.");
            return 1;
        }

        var provider = BankConnectDbContextFactory.ParseProvider(
            Environment.GetEnvironmentVariable("Data__Provider"));

        await using var db = BankConnectDbContextFactory.CreateDbContext(connectionString, provider);

        if (provider == BankConnectDatabaseProvider.SqlServer)
        {
            Console.WriteLine("Ensuring SQL Server schema...");
            await db.Database.EnsureCreatedAsync();
        }
        else
        {
            Console.WriteLine("Applying migrations...");
            await db.Database.MigrateAsync();
        }

        if (await db.SeedHistory.AnyAsync(s => s.Name == SeedMarkerName))
        {
            Console.WriteLine("Demo data already seeded; skipping.");
            return 0;
        }

        var now = DateTime.UtcNow;
        var passwordHasher = new PasswordHasher<CustomerCredentialDto>();

        var ada = await EnsureCustomerAsync(
            db,
            AdaCustomerId,
            "Ada",
            "Lovelace",
            "ada.lovelace@example.com",
            "+905551112233",
            now);

        var grace = await EnsureCustomerAsync(
            db,
            GraceCustomerId,
            "Grace",
            "Hopper",
            "grace.hopper@example.com",
            "+905554445566",
            now);

        await EnsureCredentialAsync(db, ada.CustomerId, passwordHasher, now);
        await EnsureCredentialAsync(db, grace.CustomerId, passwordHasher, now);

        var adaTry = await EnsureAccountAsync(db, AdaTryAccountId, ada.CustomerId, "TR330006100519786457841326", "TRY", 25000.00m, now);

        await EnsureAccountAsync(db, AdaUsdAccountId, ada.CustomerId, "TR120006100519786457841327", "USD", 4200.00m, now);

        var graceTry = await EnsureAccountAsync(db, GraceTryAccountId, grace.CustomerId, "TR560006100519786457841328", "TRY", 18000.75m, now);

        await EnsureAccountAsync(db, GraceEurAccountId, grace.CustomerId, "DE89370400440532013000", "EUR", 12500.75m, now);

        await EnsureTransactionAsync(
            db,
            CompletedTransactionId,
            "c0000000-0000-0000-0000-00000000000a",
            adaTry.Iban,
            graceTry.Iban,
            1500.00m,
            "TRY",
            "Rent share",
            "COMPLETED",
            null,
            now.AddDays(-5));

        await EnsureTransactionAsync(
            db,
            PendingTransactionId,
            "c0000000-0000-0000-0000-00000000000b",
            adaTry.Iban,
            graceTry.Iban,
            250.50m,
            "TRY",
            "Groceries",
            "PENDING",
            null,
            now.AddHours(-2));

        await EnsureTransactionAsync(
            db,
            FailedTransactionId,
            "c0000000-0000-0000-0000-00000000000c",
            graceTry.Iban,
            adaTry.Iban,
            9000.00m,
            "TRY",
            "Invoice payment",
            "FAILED",
            "Insufficient funds",
            now.AddDays(-1));

        db.SeedHistory.Add(new SeedHistory
        {
            Name = SeedMarkerName,
            AppliedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        Console.WriteLine("Seeding finished.");
        return 0;
    }

    private static async Task EnsureCredentialAsync(
        BankConnectDbContext db,
        Guid customerId,
        IPasswordHasher<CustomerCredentialDto> passwordHasher,
        DateTime now)
    {
        var existing = await db.CustomerCredentials.FirstOrDefaultAsync(c => c.CustomerId == customerId);
        if (existing is not null)
        {
            Console.WriteLine($"Credentials for customer {customerId} already exist, skipping.");
            return;
        }

        var credential = new CustomerCredentialDto
        {
            CustomerId = customerId,
            CreatedAt = now,
            UpdatedAt = now
        };
        credential.PasswordHash = passwordHasher.HashPassword(credential, DemoCredentials.DemoPassword);

        db.CustomerCredentials.Add(credential);
        await db.SaveChangesAsync();
        Console.WriteLine($"Inserted credentials for customer {customerId}.");
    }

    private static async Task<CustomerDto> EnsureCustomerAsync(
        BankConnectDbContext db,
        Guid customerId,
        string firstName,
        string lastName,
        string email,
        string phoneNumber,
        DateTime now)
    {
        var existing = await db.Customers.FirstOrDefaultAsync(c => c.Email == email);
        if (existing is not null)
        {
            Console.WriteLine($"Customer {email} already exists, skipping.");
            return existing;
        }

        var customer = new CustomerDto
        {
            CustomerId = customerId,
            FirstName = firstName,
            LastName = lastName,
            Email = email,
            PhoneNumber = phoneNumber,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        Console.WriteLine($"Inserted customer {email}.");
        return customer;
    }

    private static async Task<AccountDto> EnsureAccountAsync(
        BankConnectDbContext db,
        Guid accountId,
        Guid customerId,
        string iban,
        string currency,
        decimal balance,
        DateTime now)
    {
        var existing = await db.Accounts.FirstOrDefaultAsync(a => a.Iban == iban);
        if (existing is not null)
        {
            Console.WriteLine($"Account {iban} already exists, skipping.");
            return existing;
        }

        var account = new AccountDto
        {
            AccountId = accountId,
            CustomerId = customerId,
            Iban = iban,
            Currency = currency,
            Balance = balance,
            Status = "ACTIVE",
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        Console.WriteLine($"Inserted account {iban} ({currency}).");
        return account;
    }

    private static async Task EnsureTransactionAsync(
        BankConnectDbContext db,
        Guid transactionId,
        string idempotencyKey,
        string fromIban,
        string toIban,
        decimal amount,
        string currency,
        string? description,
        string status,
        string? failureReason,
        DateTime createdAt)
    {
        if (await db.Transactions.AnyAsync(t => t.IdempotencyKey == idempotencyKey))
        {
            Console.WriteLine($"Transaction {idempotencyKey} already exists, skipping.");
            return;
        }

        var transaction = new TransactionDto
        {
            TransactionId = transactionId,
            IdempotencyKey = idempotencyKey,
            FromIban = fromIban,
            ToIban = toIban,
            Amount = amount,
            Currency = currency,
            Description = description,
            Status = status,
            FailureReason = failureReason,
            CreatedAt = createdAt,
            UpdatedAt = createdAt
        };

        db.Transactions.Add(transaction);
        await db.SaveChangesAsync();
        Console.WriteLine($"Inserted {status} transaction {idempotencyKey}.");
    }
}
