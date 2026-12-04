using BankConnect.Abstractions.Models;

namespace BankConnect.Abstractions.Interfaces;

/// <summary>
/// Data layer contract for creating, querying, and settling transfer transactions.
/// Implemented by the Data team using Entity Framework Core.
/// </summary>
public interface ITransactionRepository
{
    /// <summary>
    /// Looks up an existing transaction by its client-supplied idempotency key.
    /// Used by the SOAP API layer to guarantee idempotent TransferMoney calls.
    /// </summary>
    /// <param name="idempotencyKey">Normalized GUID idempotency key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The existing <see cref="TransactionDto"/> if found; otherwise <c>null</c>.</returns>
    Task<TransactionDto?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken ct = default);

    /// <summary>
    /// Creates a new transaction with status "PENDING".
    /// Note: This method must NOT modify account balances; balance updates happen asynchronously via Service Bus.
    /// </summary>
    /// <param name="transaction">Transaction details to store as PENDING.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The persisted <see cref="TransactionDto"/>.</returns>
    Task<TransactionDto> CreatePendingAsync(TransactionDto transaction, CancellationToken ct = default);

    /// <summary>
    /// Retrieves a transaction by its unique transaction identifier.
    /// </summary>
    /// <param name="transactionId">Unique transaction identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The matching <see cref="TransactionDto"/>, or <c>null</c> if not found.</returns>
    Task<TransactionDto?> GetByIdAsync(Guid transactionId, CancellationToken ct = default);

    /// <summary>
    /// Queries transaction history matching the provided customer ID or IBAN, optional date range, and optional status.
    /// </summary>
    /// <param name="filter">Filter criteria.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of matching <see cref="TransactionDto"/> ordered by creation date descending.</returns>
    Task<IReadOnlyList<TransactionDto>> GetHistoryAsync(TransactionHistoryFilterDto filter, CancellationToken ct = default);

    /// <summary>
    /// Atomically settles a PENDING transfer: validates accounts/funds, moves balances, and sets
    /// the transaction to COMPLETED or FAILED. Idempotent: returns the existing transaction
    /// unchanged when it is already COMPLETED/FAILED. Returns null when the transaction does not exist.
    /// This is the only interface method allowed to modify balances; it belongs to the async consumer.
    /// </summary>
    /// <param name="transactionId">Unique identifier of the PENDING transaction to settle.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The settled <see cref="TransactionDto"/>, or <c>null</c> if the transaction was not found.</returns>
    Task<TransactionDto?> SettlePendingAsync(Guid transactionId, CancellationToken ct = default);
}

