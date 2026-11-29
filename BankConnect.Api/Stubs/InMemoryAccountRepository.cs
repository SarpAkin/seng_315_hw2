using System.Collections.Concurrent;
using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;

namespace BankConnect.Api.Stubs;

/// <summary>
/// Thread-safe in-memory stub implementation of <see cref="IAccountRepository"/> pre-seeded with demo accounts.
/// </summary>
public class InMemoryAccountRepository : IAccountRepository
{
    public const string DemoAccount1TryIban = "TR330006100519786457841326";
    public const string DemoAccount1UsdIban = "TR330006100519786457841327";
    public const string DemoAccount2TryIban = "TR330006100519786457841328";

    private readonly ConcurrentDictionary<string, AccountDto> _accountsByIban = new(StringComparer.OrdinalIgnoreCase);

    public InMemoryAccountRepository()
    {
        var seedTime = new DateTime(2026, 1, 15, 9, 30, 0, DateTimeKind.Utc);

        _accountsByIban[DemoAccount1TryIban] = new AccountDto
        {
            AccountId = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111"),
            CustomerId = InMemoryCustomerRepository.DemoCustomer1Id,
            Iban = DemoAccount1TryIban,
            Currency = "TRY",
            Balance = 25000.00m,
            Status = "ACTIVE",
            CreatedAt = seedTime,
            UpdatedAt = seedTime
        };

        _accountsByIban[DemoAccount1UsdIban] = new AccountDto
        {
            AccountId = Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222"),
            CustomerId = InMemoryCustomerRepository.DemoCustomer1Id,
            Iban = DemoAccount1UsdIban,
            Currency = "USD",
            Balance = 1500.00m,
            Status = "ACTIVE",
            CreatedAt = seedTime,
            UpdatedAt = seedTime
        };

        _accountsByIban[DemoAccount2TryIban] = new AccountDto
        {
            AccountId = Guid.Parse("bbbbbbbb-1111-1111-1111-111111111111"),
            CustomerId = InMemoryCustomerRepository.DemoCustomer2Id,
            Iban = DemoAccount2TryIban,
            Currency = "TRY",
            Balance = 12000.00m,
            Status = "ACTIVE",
            CreatedAt = seedTime,
            UpdatedAt = seedTime
        };
    }

    public Task<AccountDto> CreateAsync(AccountDto account, CancellationToken ct = default)
    {
        var copy = Clone(account);
        _accountsByIban[copy.Iban] = copy;
        return Task.FromResult(Clone(copy));
    }

    public Task<AccountDto?> GetByIbanAsync(string iban, CancellationToken ct = default)
    {
        return Task.FromResult(_accountsByIban.TryGetValue(iban, out var account) ? Clone(account) : null);
    }

    public Task<IReadOnlyList<AccountDto>> GetByCustomerIdAsync(Guid customerId, CancellationToken ct = default)
    {
        var list = _accountsByIban.Values
            .Where(a => a.CustomerId == customerId)
            .OrderBy(a => a.CreatedAt)
            .Select(Clone)
            .ToList();

        return Task.FromResult<IReadOnlyList<AccountDto>>(list);
    }

    private static AccountDto Clone(AccountDto src) => new()
    {
        AccountId = src.AccountId,
        CustomerId = src.CustomerId,
        Iban = src.Iban,
        Currency = src.Currency,
        Balance = src.Balance,
        Status = src.Status,
        CreatedAt = src.CreatedAt,
        UpdatedAt = src.UpdatedAt
    };
}

