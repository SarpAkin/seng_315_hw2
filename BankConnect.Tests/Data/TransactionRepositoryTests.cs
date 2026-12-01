using BankConnect.Abstractions.Models;
using BankConnect.Data;
using BankConnect.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BankConnect.Tests.Data;

public class TransactionRepositoryTests
{
    private const string IbanA = "TR330006100519786457841326";
    private const string IbanB = "DE89370400440532013000";
    private const string IbanC = "GB82WEST12345698765432";
    private const string IbanD = "NL91ABNA0417164300";

    private static TransactionDto NewTransaction(
        string fromIban,
        string toIban,
        string status = "PENDING",
        DateTime? createdAt = null,
        string? idempotencyKey = null)
    {
        var timestamp = createdAt ?? DateTime.UtcNow;

        return new TransactionDto
        {
            TransactionId = Guid.NewGuid(),
            IdempotencyKey = idempotencyKey ?? Guid.NewGuid().ToString("D"),
            FromIban = fromIban,
            ToIban = toIban,
            Amount = 100m,
            Currency = "TRY",
            Description = "test transfer",
            Status = status,
            CreatedAt = timestamp,
            UpdatedAt = timestamp
        };
    }

    private static async Task SeedTransactionsAsync(
        DbContextOptions<BankConnectDbContext> options,
        params TransactionDto[] transactions)
    {
        await using var db = new BankConnectDbContext(options);
        db.Transactions.AddRange(transactions);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task CreatePendingAsync_ForcesPendingStatus_AndPersists()
    {
        var options = DataTestDatabase.CreateOptions();
        var transaction = NewTransaction(IbanA, IbanB, status: "COMPLETED");

        await using (var db = new BankConnectDbContext(options))
        {
            var created = await new TransactionRepository(db).CreatePendingAsync(transaction);

            Assert.Equal("PENDING", created.Status);
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var stored = await new TransactionRepository(db).GetByIdAsync(transaction.TransactionId);

            Assert.NotNull(stored);
            Assert.Equal("PENDING", stored!.Status);
        }
    }

    [Fact]
    public async Task CreatePendingAsync_DuplicateIdempotencyKey_ReturnsExistingAndDoesNotInsertSecond()
    {
        var options = DataTestDatabase.CreateOptions();
        var idempotencyKey = Guid.NewGuid().ToString("D");
        var first = NewTransaction(IbanA, IbanB, idempotencyKey: idempotencyKey);
        var second = NewTransaction(IbanB, IbanC, idempotencyKey: idempotencyKey);

        await using (var db = new BankConnectDbContext(options))
        {
            var repository = new TransactionRepository(db);

            var firstResult = await repository.CreatePendingAsync(first);
            var secondResult = await repository.CreatePendingAsync(second);

            Assert.Equal(first.TransactionId, firstResult.TransactionId);
            Assert.Equal(first.TransactionId, secondResult.TransactionId);
            Assert.Equal(first.Status, secondResult.Status);
            Assert.Equal(idempotencyKey, secondResult.IdempotencyKey);
        }

        await using (var db = new BankConnectDbContext(options))
        {
            Assert.Equal(1, await db.Transactions.CountAsync());
        }
    }

    [Fact]
    public async Task GetByIdAsync_And_GetByIdempotencyKeyAsync_ReturnMatchesOrNull()
    {
        var options = DataTestDatabase.CreateOptions();
        var transaction = NewTransaction(IbanA, IbanB);

        await SeedTransactionsAsync(options, transaction);

        await using var db = new BankConnectDbContext(options);
        var repository = new TransactionRepository(db);

        var byId = await repository.GetByIdAsync(transaction.TransactionId);
        var byKey = await repository.GetByIdempotencyKeyAsync(transaction.IdempotencyKey);
        var unknownById = await repository.GetByIdAsync(Guid.NewGuid());
        var unknownByKey = await repository.GetByIdempotencyKeyAsync(Guid.NewGuid().ToString("D"));

        Assert.NotNull(byId);
        Assert.Equal(transaction.TransactionId, byId!.TransactionId);
        Assert.NotNull(byKey);
        Assert.Equal(transaction.TransactionId, byKey!.TransactionId);
        Assert.Null(unknownById);
        Assert.Null(unknownByKey);
    }

    [Fact]
    public async Task GetHistoryAsync_ByIban_MatchesSenderOrReceiver_CaseInsensitively()
    {
        var options = DataTestDatabase.CreateOptions();
        var asSender = NewTransaction(IbanA, IbanB);
        var asReceiver = NewTransaction(IbanC, IbanA);
        var unrelated = NewTransaction(IbanB, IbanC);

        await SeedTransactionsAsync(options, asSender, asReceiver, unrelated);

        await using var db = new BankConnectDbContext(options);
        var history = await new TransactionRepository(db).GetHistoryAsync(
            new TransactionHistoryFilterDto { Iban = IbanA.ToLowerInvariant() });

        var ids = history.Select(transaction => transaction.TransactionId).ToHashSet();

        Assert.Equal(2, ids.Count);
        Assert.Contains(asSender.TransactionId, ids);
        Assert.Contains(asReceiver.TransactionId, ids);
        Assert.DoesNotContain(unrelated.TransactionId, ids);
    }

    [Fact]
    public async Task GetHistoryAsync_ByCustomerId_UsesOwnedAccountsOnly()
    {
        var options = DataTestDatabase.CreateOptions();
        var customerA = Guid.NewGuid();
        var customerB = Guid.NewGuid();
        var timestamp = DateTime.UtcNow;

        var fromCustomerA = NewTransaction(IbanA, IbanB);
        var toCustomerA = NewTransaction(IbanB, IbanC);
        var onlyCustomerB = NewTransaction(IbanB, IbanB);

        await using (var db = new BankConnectDbContext(options))
        {
            db.Accounts.AddRange(
                new AccountDto { AccountId = Guid.NewGuid(), CustomerId = customerA, Iban = IbanA, Currency = "TRY", CreatedAt = timestamp, UpdatedAt = timestamp },
                new AccountDto { AccountId = Guid.NewGuid(), CustomerId = customerA, Iban = IbanC, Currency = "TRY", CreatedAt = timestamp, UpdatedAt = timestamp },
                new AccountDto { AccountId = Guid.NewGuid(), CustomerId = customerB, Iban = IbanB, Currency = "TRY", CreatedAt = timestamp, UpdatedAt = timestamp });
            db.Transactions.AddRange(fromCustomerA, toCustomerA, onlyCustomerB);
            await db.SaveChangesAsync();
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var history = await new TransactionRepository(db).GetHistoryAsync(
                new TransactionHistoryFilterDto { CustomerId = customerA });

            var ids = history.Select(transaction => transaction.TransactionId).ToHashSet();

            Assert.Equal(2, ids.Count);
            Assert.Contains(fromCustomerA.TransactionId, ids);
            Assert.Contains(toCustomerA.TransactionId, ids);
            Assert.DoesNotContain(onlyCustomerB.TransactionId, ids);
        }
    }

    [Fact]
    public async Task GetHistoryAsync_AppliesInclusiveDateRangeAndStatus_AndOrdersNewestFirst()
    {
        var options = DataTestDatabase.CreateOptions();
        var start = new DateTime(2024, 6, 1, 12, 0, 0, DateTimeKind.Utc);

        var beforeRange = NewTransaction(IbanA, IbanB, "COMPLETED", start.AddHours(-2));
        var fromBoundary = NewTransaction(IbanA, IbanB, "completed", start);
        var wrongStatus = NewTransaction(IbanA, IbanB, "PENDING", start.AddMinutes(30));
        var insideNewer = NewTransaction(IbanA, IbanB, "COMPLETED", start.AddHours(1));
        var toBoundary = NewTransaction(IbanA, IbanB, "Completed", start.AddHours(2));
        var afterRange = NewTransaction(IbanA, IbanB, "COMPLETED", start.AddHours(3));

        await SeedTransactionsAsync(
            options, beforeRange, fromBoundary, wrongStatus, insideNewer, toBoundary, afterRange);

        await using var db = new BankConnectDbContext(options);
        var history = await new TransactionRepository(db).GetHistoryAsync(new TransactionHistoryFilterDto
        {
            FromDate = start,
            ToDate = start.AddHours(2),
            Status = "COMPLETED"
        });

        Assert.Equal(
            new[] { toBoundary.TransactionId, insideNewer.TransactionId, fromBoundary.TransactionId },
            history.Select(transaction => transaction.TransactionId));
    }

    [Fact]
    public async Task GetHistoryAsync_NoMatches_ReturnsEmpty()
    {
        var options = DataTestDatabase.CreateOptions();
        await SeedTransactionsAsync(options, NewTransaction(IbanA, IbanB));

        await using var db = new BankConnectDbContext(options);
        var repository = new TransactionRepository(db);

        var unknownIban = await repository.GetHistoryAsync(
            new TransactionHistoryFilterDto { Iban = IbanD });
        var unknownCustomer = await repository.GetHistoryAsync(
            new TransactionHistoryFilterDto { CustomerId = Guid.NewGuid() });
        var unknownStatus = await repository.GetHistoryAsync(
            new TransactionHistoryFilterDto { Status = "FAILED" });

        Assert.Empty(unknownIban);
        Assert.Empty(unknownCustomer);
        Assert.Empty(unknownStatus);
    }

    [Fact]
    public async Task CreatePendingAsync_DoesNotChangeAccountBalances()
    {
        var options = DataTestDatabase.CreateOptions();
        var timestamp = DateTime.UtcNow;

        await using (var db = new BankConnectDbContext(options))
        {
            db.Accounts.AddRange(
                new AccountDto { AccountId = Guid.NewGuid(), CustomerId = Guid.NewGuid(), Iban = IbanA, Currency = "TRY", Balance = 1_500.75m, CreatedAt = timestamp, UpdatedAt = timestamp },
                new AccountDto { AccountId = Guid.NewGuid(), CustomerId = Guid.NewGuid(), Iban = IbanB, Currency = "TRY", Balance = 250.25m, CreatedAt = timestamp, UpdatedAt = timestamp });
            await db.SaveChangesAsync();
        }

        decimal fromBefore;
        decimal toBefore;

        await using (var db = new BankConnectDbContext(options))
        {
            var accountRepository = new AccountRepository(db);
            fromBefore = (await accountRepository.GetByIbanAsync(IbanA))!.Balance;
            toBefore = (await accountRepository.GetByIbanAsync(IbanB))!.Balance;
        }

        var transaction = NewTransaction(IbanA, IbanB, status: "COMPLETED");

        await using (var db = new BankConnectDbContext(options))
        {
            await new TransactionRepository(db).CreatePendingAsync(transaction);
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var accountRepository = new AccountRepository(db);
            var fromAfter = await accountRepository.GetByIbanAsync(IbanA);
            var toAfter = await accountRepository.GetByIbanAsync(IbanB);

            Assert.NotNull(fromAfter);
            Assert.NotNull(toAfter);
            Assert.Equal(fromBefore, fromAfter!.Balance);
            Assert.Equal(toBefore, toAfter!.Balance);
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var stored = await new TransactionRepository(db).GetByIdAsync(transaction.TransactionId);
            Assert.NotNull(stored);
            Assert.Equal("PENDING", stored!.Status);
        }
    }
}
