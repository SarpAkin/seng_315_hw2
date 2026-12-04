using BankConnect.Abstractions.Models;
using BankConnect.Data;
using BankConnect.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BankConnect.Tests.Data;

public class TransferSettlementTests
{
    private const string IbanA = "TR330006100519786457841326";
    private const string IbanB = "DE89370400440532013000";
    private const string IbanUnknown = "GB82WEST12345698765432";

    private static readonly DateTime SeedTime = DateTime.UtcNow.AddDays(-1);

    private static AccountDto NewAccount(string iban, decimal balance, string currency = "TRY", string status = "ACTIVE")
    {
        return new AccountDto
        {
            AccountId = Guid.NewGuid(),
            CustomerId = Guid.NewGuid(),
            Iban = iban,
            Currency = currency,
            Balance = balance,
            Status = status,
            CreatedAt = SeedTime,
            UpdatedAt = SeedTime
        };
    }

    private static TransactionDto NewPendingTransaction(
        string fromIban,
        string toIban,
        decimal amount,
        string currency = "TRY")
    {
        return new TransactionDto
        {
            TransactionId = Guid.NewGuid(),
            IdempotencyKey = Guid.NewGuid().ToString("D"),
            FromIban = fromIban,
            ToIban = toIban,
            Amount = amount,
            Currency = currency,
            Description = "settlement test",
            Status = "PENDING",
            CreatedAt = SeedTime,
            UpdatedAt = SeedTime
        };
    }

    private static async Task SeedAsync(
        DbContextOptions<BankConnectDbContext> options,
        IEnumerable<AccountDto> accounts,
        params TransactionDto[] transactions)
    {
        await using var db = new BankConnectDbContext(options);
        db.Accounts.AddRange(accounts);
        db.Transactions.AddRange(transactions);
        await db.SaveChangesAsync();
    }

    private static async Task<AccountDto> GetAccountAsync(
        DbContextOptions<BankConnectDbContext> options,
        string iban)
    {
        await using var db = new BankConnectDbContext(options);
        return await new AccountRepository(db).GetByIbanAsync(iban)
            ?? throw new InvalidOperationException($"Account '{iban}' was not seeded.");
    }

    [Fact]
    public async Task SettlePendingAsync_PendingTransfer_MovesFundsAndMarksCompleted()
    {
        var options = DataTestDatabase.CreateOptions();
        var transaction = NewPendingTransaction(IbanA, IbanB, 250m);

        await SeedAsync(
            options,
            new[] { NewAccount(IbanA, 1_000m), NewAccount(IbanB, 500m) },
            transaction);

        TransactionDto? settled;
        await using (var db = new BankConnectDbContext(options))
        {
            settled = await new TransactionRepository(db).SettlePendingAsync(transaction.TransactionId);
        }

        Assert.NotNull(settled);
        Assert.Equal("COMPLETED", settled!.Status);
        Assert.Null(settled.FailureReason);
        Assert.True(settled.UpdatedAt > SeedTime);

        var from = await GetAccountAsync(options, IbanA);
        var to = await GetAccountAsync(options, IbanB);

        Assert.Equal(750m, from.Balance);
        Assert.Equal(750m, to.Balance);
        Assert.True(from.UpdatedAt > SeedTime);
        Assert.True(to.UpdatedAt > SeedTime);
    }

    [Fact]
    public async Task SettlePendingAsync_WhenCalledTwice_DoesNotMoveFundsTwice()
    {
        var options = DataTestDatabase.CreateOptions();
        var transaction = NewPendingTransaction(IbanA, IbanB, 250m);

        await SeedAsync(
            options,
            new[] { NewAccount(IbanA, 1_000m), NewAccount(IbanB, 500m) },
            transaction);

        await using (var db = new BankConnectDbContext(options))
        {
            var repository = new TransactionRepository(db);

            var first = await repository.SettlePendingAsync(transaction.TransactionId);
            var second = await repository.SettlePendingAsync(transaction.TransactionId);

            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.Equal("COMPLETED", first!.Status);
            Assert.Equal("COMPLETED", second!.Status);
            Assert.Equal(first.UpdatedAt, second.UpdatedAt);
        }

        var from = await GetAccountAsync(options, IbanA);
        var to = await GetAccountAsync(options, IbanB);

        Assert.Equal(750m, from.Balance);
        Assert.Equal(750m, to.Balance);
    }

    [Fact]
    public async Task SettlePendingAsync_InsufficientFunds_MarksFailedAndLeavesBalancesUnchanged()
    {
        var options = DataTestDatabase.CreateOptions();
        var transaction = NewPendingTransaction(IbanA, IbanB, 2_000m);

        await SeedAsync(
            options,
            new[] { NewAccount(IbanA, 1_000m), NewAccount(IbanB, 500m) },
            transaction);

        TransactionDto? settled;
        await using (var db = new BankConnectDbContext(options))
        {
            settled = await new TransactionRepository(db).SettlePendingAsync(transaction.TransactionId);
        }

        Assert.NotNull(settled);
        Assert.Equal("FAILED", settled!.Status);
        Assert.False(string.IsNullOrWhiteSpace(settled.FailureReason));

        var from = await GetAccountAsync(options, IbanA);
        var to = await GetAccountAsync(options, IbanB);

        Assert.Equal(1_000m, from.Balance);
        Assert.Equal(500m, to.Balance);
    }

    [Fact]
    public async Task SettlePendingAsync_MissingAccount_MarksFailed()
    {
        var options = DataTestDatabase.CreateOptions();
        var transaction = NewPendingTransaction(IbanA, IbanUnknown, 100m);

        await SeedAsync(options, new[] { NewAccount(IbanA, 1_000m) }, transaction);

        TransactionDto? settled;
        await using (var db = new BankConnectDbContext(options))
        {
            settled = await new TransactionRepository(db).SettlePendingAsync(transaction.TransactionId);
        }

        Assert.NotNull(settled);
        Assert.Equal("FAILED", settled!.Status);
        Assert.False(string.IsNullOrWhiteSpace(settled.FailureReason));

        var from = await GetAccountAsync(options, IbanA);
        Assert.Equal(1_000m, from.Balance);
    }

    [Fact]
    public async Task SettlePendingAsync_UnknownTransaction_ReturnsNull()
    {
        var options = DataTestDatabase.CreateOptions();

        await using var db = new BankConnectDbContext(options);
        var result = await new TransactionRepository(db).SettlePendingAsync(Guid.NewGuid());

        Assert.Null(result);
    }

    [Fact]
    public async Task SettlePendingAsync_CurrencyMismatch_MarksFailed()
    {
        var options = DataTestDatabase.CreateOptions();
        var transaction = NewPendingTransaction(IbanA, IbanB, 100m, currency: "USD");

        await SeedAsync(
            options,
            new[] { NewAccount(IbanA, 1_000m, "TRY"), NewAccount(IbanB, 500m, "TRY") },
            transaction);

        TransactionDto? settled;
        await using (var db = new BankConnectDbContext(options))
        {
            settled = await new TransactionRepository(db).SettlePendingAsync(transaction.TransactionId);
        }

        Assert.NotNull(settled);
        Assert.Equal("FAILED", settled!.Status);
        Assert.False(string.IsNullOrWhiteSpace(settled.FailureReason));

        var from = await GetAccountAsync(options, IbanA);
        var to = await GetAccountAsync(options, IbanB);

        Assert.Equal(1_000m, from.Balance);
        Assert.Equal(500m, to.Balance);
    }
}
