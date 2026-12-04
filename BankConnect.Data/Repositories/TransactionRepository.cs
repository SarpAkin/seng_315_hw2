using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using Microsoft.EntityFrameworkCore;

namespace BankConnect.Data.Repositories;

/// <summary>
/// EF Core implementation of <see cref="ITransactionRepository"/>. Transactions are created as
/// PENDING only; <see cref="SettlePendingAsync"/> is the single method that moves balances.
/// </summary>
public class TransactionRepository : ITransactionRepository
{
    private const int MaxSettlementAttempts = 3;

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

    public async Task<TransactionDto?> SettlePendingAsync(Guid transactionId, CancellationToken ct = default)
    {
        for (var attempt = 1; attempt <= MaxSettlementAttempts; attempt++)
        {
            _context.ChangeTracker.Clear();

            var transaction = await _context.Transactions
                .FirstOrDefaultAsync(t => t.TransactionId == transactionId, ct);

            if (transaction is null)
            {
                _context.ChangeTracker.Clear();
                return null;
            }

            if (!string.Equals(transaction.Status, "PENDING", StringComparison.OrdinalIgnoreCase))
            {
                _context.ChangeTracker.Clear();
                return transaction;
            }

            var fromAccount = await _context.Accounts
                .FirstOrDefaultAsync(a => a.Iban.ToUpper() == transaction.FromIban.ToUpper(), ct);
            var toAccount = await _context.Accounts
                .FirstOrDefaultAsync(a => a.Iban.ToUpper() == transaction.ToIban.ToUpper(), ct);

            var now = DateTime.UtcNow;
            var failureReason = GetSettlementFailureReason(transaction, fromAccount, toAccount);

            if (failureReason is not null)
            {
                transaction.Status = "FAILED";
                transaction.FailureReason = failureReason;
                transaction.UpdatedAt = now;
            }
            else
            {
                fromAccount!.Balance -= transaction.Amount;
                toAccount!.Balance += transaction.Amount;
                fromAccount.UpdatedAt = now;
                toAccount.UpdatedAt = now;
                transaction.Status = "COMPLETED";
                transaction.FailureReason = null;
                transaction.UpdatedAt = now;
            }

            try
            {
                await _context.SaveChangesAsync(ct);
                _context.ChangeTracker.Clear();
                return transaction;
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxSettlementAttempts)
            {
                _context.ChangeTracker.Clear();

                var current = await _context.Transactions
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.TransactionId == transactionId, ct);

                if (current is null)
                {
                    return null;
                }

                if (!string.Equals(current.Status, "PENDING", StringComparison.OrdinalIgnoreCase))
                {
                    return current;
                }
            }
        }

        throw new DbUpdateConcurrencyException(
            $"Could not settle transaction '{transactionId}' after {MaxSettlementAttempts} attempts.");
    }

    private static string? GetSettlementFailureReason(
        TransactionDto transaction,
        AccountDto? fromAccount,
        AccountDto? toAccount)
    {
        if (transaction.Amount <= 0)
        {
            return "Transfer amount must be greater than zero.";
        }

        if (string.Equals(transaction.FromIban, transaction.ToIban, StringComparison.OrdinalIgnoreCase))
        {
            return "Source and destination accounts must be different.";
        }

        if (fromAccount is null || toAccount is null)
        {
            return "Source or destination account was not found.";
        }

        if (!string.Equals(fromAccount.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(toAccount.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
        {
            return "Source or destination account is not active.";
        }

        if (!string.Equals(fromAccount.Currency, transaction.Currency, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(toAccount.Currency, transaction.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return "Account currency does not match the transaction currency.";
        }

        if (fromAccount.Balance < transaction.Amount)
        {
            return "Insufficient funds.";
        }

        return null;
    }
}
