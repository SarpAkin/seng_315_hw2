using System.Collections.Concurrent;
using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;

namespace BankConnect.Api.Stubs;

/// <summary>
/// Thread-safe in-memory stub implementation of <see cref="ITransactionRepository"/> pre-seeded with a demo transaction.
/// </summary>
public class InMemoryTransactionRepository : ITransactionRepository
{
    public static readonly Guid DemoCompletedTransactionId = Guid.Parse("cccccccc-1111-1111-1111-111111111111");
    public const string DemoCompletedIdempotencyKey = "dddddddd-1111-1111-1111-111111111111";

    private readonly IAccountRepository _accountRepository;
    private readonly ConcurrentDictionary<Guid, TransactionDto> _transactionsById = new();
    private readonly ConcurrentDictionary<string, Guid> _transactionIdByIdempotencyKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _syncLock = new();

    public InMemoryTransactionRepository(IAccountRepository accountRepository)
    {
        _accountRepository = accountRepository;

        var seedTime = new DateTime(2026, 1, 20, 14, 0, 0, DateTimeKind.Utc);
        var demoTx = new TransactionDto
        {
            TransactionId = DemoCompletedTransactionId,
            IdempotencyKey = DemoCompletedIdempotencyKey,
            FromIban = InMemoryAccountRepository.DemoAccount1TryIban,
            ToIban = InMemoryAccountRepository.DemoAccount2TryIban,
            Amount = 500.00m,
            Currency = "TRY",
            Description = "Demo initial rent payment",
            Status = "COMPLETED",
            CreatedAt = seedTime,
            UpdatedAt = seedTime.AddSeconds(5)
        };

        _transactionsById[demoTx.TransactionId] = demoTx;
        _transactionIdByIdempotencyKey[demoTx.IdempotencyKey] = demoTx.TransactionId;
    }

    public Task<TransactionDto?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken ct = default)
    {
        if (_transactionIdByIdempotencyKey.TryGetValue(idempotencyKey, out var txId) &&
            _transactionsById.TryGetValue(txId, out var tx))
        {
            return Task.FromResult<TransactionDto?>(Clone(tx));
        }

        return Task.FromResult<TransactionDto?>(null);
    }

    public Task<TransactionDto> CreatePendingAsync(TransactionDto transaction, CancellationToken ct = default)
    {
        lock (_syncLock)
        {
            if (_transactionIdByIdempotencyKey.TryGetValue(transaction.IdempotencyKey, out var existingId) &&
                _transactionsById.TryGetValue(existingId, out var existingTx))
            {
                return Task.FromResult(Clone(existingTx));
            }

            var copy = Clone(transaction);
            copy.Status = "PENDING";
            _transactionsById[copy.TransactionId] = copy;
            _transactionIdByIdempotencyKey[copy.IdempotencyKey] = copy.TransactionId;
            return Task.FromResult(Clone(copy));
        }
    }

    public Task<TransactionDto?> GetByIdAsync(Guid transactionId, CancellationToken ct = default)
    {
        return Task.FromResult(_transactionsById.TryGetValue(transactionId, out var tx) ? Clone(tx) : null);
    }

    public async Task<IReadOnlyList<TransactionDto>> GetHistoryAsync(TransactionHistoryFilterDto filter, CancellationToken ct = default)
    {
        HashSet<string>? customerIbans = null;
        if (filter.CustomerId.HasValue)
        {
            var accounts = await _accountRepository.GetByCustomerIdAsync(filter.CustomerId.Value, ct);
            customerIbans = accounts.Select(a => a.Iban).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        var query = _transactionsById.Values.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(filter.Iban))
        {
            query = query.Where(t =>
                string.Equals(t.FromIban, filter.Iban, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.ToIban, filter.Iban, StringComparison.OrdinalIgnoreCase));
        }

        if (customerIbans is not null)
        {
            query = query.Where(t => customerIbans.Contains(t.FromIban) || customerIbans.Contains(t.ToIban));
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
            query = query.Where(t => string.Equals(t.Status, filter.Status, StringComparison.OrdinalIgnoreCase));
        }

        var results = query
            .OrderByDescending(t => t.CreatedAt)
            .Select(Clone)
            .ToList();

        return results;
    }

    public Task<TransactionDto?> SettlePendingAsync(Guid transactionId, CancellationToken ct = default)
    {
        throw new NotSupportedException(
            "In-memory transaction stubs do not support settlement. The Service Bus consumer is disabled " +
            "when Messaging:UseInMemoryStubs=true; run with the real data layer and messaging enabled to settle transfers.");
    }

    private static TransactionDto Clone(TransactionDto src) => new()
    {
        TransactionId = src.TransactionId,
        IdempotencyKey = src.IdempotencyKey,
        FromIban = src.FromIban,
        ToIban = src.ToIban,
        Amount = src.Amount,
        Currency = src.Currency,
        Description = src.Description,
        Status = src.Status,
        FailureReason = src.FailureReason,
        CreatedAt = src.CreatedAt,
        UpdatedAt = src.UpdatedAt
    };
}

