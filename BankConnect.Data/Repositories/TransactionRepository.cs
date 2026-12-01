using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using Microsoft.EntityFrameworkCore;

namespace BankConnect.Data.Repositories;

/// <summary>
/// EF Core implementation of <see cref="ITransactionRepository"/>. Transactions are persisted as
/// PENDING only; balances are never touched here.
/// </summary>
public class TransactionRepository : ITransactionRepository
{
    private readonly BankConnectDbContext _context;

    public TransactionRepository(BankConnectDbContext context)
    {
        _context = context;
    }

    public Task<TransactionDto?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken ct = default)
    {
        return _context.Transactions
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.IdempotencyKey == idempotencyKey, ct);
    }

    public async Task<TransactionDto> CreatePendingAsync(TransactionDto transaction, CancellationToken ct = default)
    {
        var existing = await _context.Transactions
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.IdempotencyKey == transaction.IdempotencyKey, ct);

        if (existing is not null)
        {
            return existing;
        }

        transaction.Status = "PENDING";
        _context.Transactions.Add(transaction);

        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            _context.Entry(transaction).State = EntityState.Detached;

            var duplicate = await _context.Transactions
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.IdempotencyKey == transaction.IdempotencyKey, ct);

            if (duplicate is not null)
            {
                return duplicate;
            }

            throw;
        }

        _context.Entry(transaction).State = EntityState.Detached;

        return transaction;
    }

    public Task<TransactionDto?> GetByIdAsync(Guid transactionId, CancellationToken ct = default)
    {
        return _context.Transactions
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransactionId == transactionId, ct);
    }

    public async Task<IReadOnlyList<TransactionDto>> GetHistoryAsync(
        TransactionHistoryFilterDto filter,
        CancellationToken ct = default)
    {
        var query = _context.Transactions.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(filter.Iban))
        {
            var normalizedIban = filter.Iban.ToUpperInvariant();
            query = query.Where(t =>
                t.FromIban.ToUpper() == normalizedIban ||
                t.ToIban.ToUpper() == normalizedIban);
        }

        if (filter.CustomerId.HasValue)
        {
            var customerId = filter.CustomerId.Value;
            var customerIbans = _context.Accounts
                .AsNoTracking()
                .Where(a => a.CustomerId == customerId)
                .Select(a => a.Iban);

            query = query.Where(t =>
                customerIbans.Contains(t.FromIban) ||
                customerIbans.Contains(t.ToIban));
        }

        if (filter.FromDate.HasValue)
        {
            query = query.Where(t => t.CreatedAt >= filter.FromDate.Value);
        }

        if (filter.ToDate.HasValue)
        {
            query = query.Where(t => t.CreatedAt <= filter.ToDate.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            var normalizedStatus = filter.Status.ToUpperInvariant();
            query = query.Where(t => t.Status.ToUpper() == normalizedStatus);
        }

        return await query
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync(ct);
    }
}
