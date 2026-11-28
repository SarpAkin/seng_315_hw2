namespace BankConnect.Abstractions.Models;

/// <summary>
/// Data transfer object representing a money transfer transaction.
/// </summary>
public class TransactionDto
{
    /// <summary>
    /// Unique identifier of the transaction.
    /// </summary>
    public Guid TransactionId { get; set; }

    /// <summary>
    /// Client-supplied idempotency key (GUID string) used to deduplicate retry requests.
    /// </summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>
    /// Source account IBAN.
    /// </summary>
    public string FromIban { get; set; } = string.Empty;

    /// <summary>
    /// Destination account IBAN.
    /// </summary>
    public string ToIban { get; set; } = string.Empty;

    /// <summary>
    /// Transfer amount (must be strictly positive).
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Three-letter ISO currency code (TRY, USD, EUR).
    /// </summary>
    public string Currency { get; set; } = string.Empty;

    /// <summary>
    /// Optional user-facing transfer description or reference note.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Lifecycle status of the transfer: PENDING, COMPLETED, or FAILED.
    /// </summary>
    public string Status { get; set; } = "PENDING";

    /// <summary>
    /// Optional reason populated by the asynchronous processor if Status is FAILED.
    /// </summary>
    public string? FailureReason { get; set; }

    /// <summary>
    /// UTC timestamp when the transaction was created.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// UTC timestamp when the transaction status was last updated.
    /// </summary>
    public DateTime UpdatedAt { get; set; }
}

