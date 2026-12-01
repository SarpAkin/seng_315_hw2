using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using Microsoft.EntityFrameworkCore;

namespace BankConnect.Data.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IAccountRepository"/>. This repository never modifies
/// balances; balance changes belong to the asynchronous messaging worker.
/// </summary>
public class AccountRepository : IAccountRepository
{
    private readonly BankConnectDbContext _context;

    public AccountRepository(BankConnectDbContext context)
    {
        _context = context;
    }

    public async Task<AccountDto> CreateAsync(AccountDto account, CancellationToken ct = default)
    {
        _context.Accounts.Add(account);
        await _context.SaveChangesAsync(ct);
        _context.Entry(account).State = EntityState.Detached;

        return account;
    }

    public Task<AccountDto?> GetByIbanAsync(string iban, CancellationToken ct = default)
    {
        var normalizedIban = iban.ToUpperInvariant();

        return _context.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Iban.ToUpper() == normalizedIban, ct);
    }

    public async Task<IReadOnlyList<AccountDto>> GetByCustomerIdAsync(Guid customerId, CancellationToken ct = default)
    {
        return await _context.Accounts
            .AsNoTracking()
            .Where(a => a.CustomerId == customerId)
            .OrderBy(a => a.CreatedAt)
            .ToListAsync(ct);
    }
}
