using BankConnect.Abstractions.Models;
using BankConnect.Data;
using BankConnect.Data.Repositories;
using Xunit;

namespace BankConnect.Tests.Data;

public class AccountRepositoryTests
{
    private const string TurkishIban = "TR330006100519786457841326";

    private static AccountDto NewAccount(Guid customerId, string iban, DateTime createdAt)
    {
        return new AccountDto
        {
            AccountId = Guid.NewGuid(),
            CustomerId = customerId,
            Iban = iban,
            Currency = "TRY",
            Balance = 1_000m,
            Status = "ACTIVE",
            CreatedAt = createdAt,
            UpdatedAt = createdAt
        };
    }

    [Fact]
    public async Task CreateAsync_PersistsAccount_AndGetByIbanIsCaseInsensitive()
    {
        var options = DataTestDatabase.CreateOptions();
        var customerId = Guid.NewGuid();
        var account = NewAccount(customerId, TurkishIban, DateTime.UtcNow);

        await using (var db = new BankConnectDbContext(options))
        {
            var created = await new AccountRepository(db).CreateAsync(account);

            Assert.Equal(account.AccountId, created.AccountId);
            Assert.Equal(TurkishIban, created.Iban);
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var repository = new AccountRepository(db);

            var found = await repository.GetByIbanAsync(account.Iban.ToLowerInvariant());
            var unknown = await repository.GetByIbanAsync("DE89370400440532013000");

            Assert.NotNull(found);
            Assert.Equal(account.AccountId, found!.AccountId);
            Assert.Equal(customerId, found.CustomerId);
            Assert.Null(unknown);
        }
    }

    [Fact]
    public async Task GetByCustomerIdAsync_ReturnsOnlyOwnedAccounts_OrderedByCreatedAt()
    {
        var options = DataTestDatabase.CreateOptions();
        var customerA = Guid.NewGuid();
        var customerB = Guid.NewGuid();
        var baseTime = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        var newestA = NewAccount(customerA, "DE89370400440532013000", baseTime.AddDays(3));
        var oldestA = NewAccount(customerA, "GB82WEST12345698765432", baseTime.AddDays(1));
        var middleA = NewAccount(customerA, "NL91ABNA0417164300", baseTime.AddDays(2));
        var otherB = NewAccount(customerB, "FR1420041010050500013M02606", baseTime.AddDays(1));

        await using (var db = new BankConnectDbContext(options))
        {
            db.Accounts.AddRange(newestA, oldestA, middleA, otherB);
            await db.SaveChangesAsync();
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var accounts = await new AccountRepository(db).GetByCustomerIdAsync(customerA);

            Assert.Equal(3, accounts.Count);
            Assert.All(accounts, account => Assert.Equal(customerA, account.CustomerId));
            Assert.Equal(
                new[] { oldestA.AccountId, middleA.AccountId, newestA.AccountId },
                accounts.Select(account => account.AccountId));
        }
    }

    [Fact]
    public async Task GetByCustomerIdAsync_UnknownCustomer_ReturnsEmpty()
    {
        var options = DataTestDatabase.CreateOptions();
        var baseTime = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        await using (var db = new BankConnectDbContext(options))
        {
            db.Accounts.Add(NewAccount(Guid.NewGuid(), TurkishIban, baseTime));
            await db.SaveChangesAsync();
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var accounts = await new AccountRepository(db).GetByCustomerIdAsync(Guid.NewGuid());

            Assert.Empty(accounts);
        }
    }
}
