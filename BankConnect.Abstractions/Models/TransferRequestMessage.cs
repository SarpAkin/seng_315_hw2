namespace BankConnect.Abstractions.Models;

/// <summary>
/// Message contract published to Azure Service Bus when a transfer request is accepted as PENDING.
/// The Messaging layer consumes this message to execute the actual balance movement asynchronously.
/// </summary>
public class TransferRequestMessage
{
    /// <summary>
    /// Unique identifier of the PENDING transaction record created in the database.
    /// </summary>
    public Guid TransactionId { get; set; }

    /// <summary>
    /// Client-supplied idempotency key (GUID string).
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
    /// Transfer amount.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Three-letter ISO currency code (TRY, USD, EUR).
    /// </summary>
    public string Currency { get; set; } = string.Empty;

    /// <summary>
    /// Optional transfer description.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Per-request correlation ID for end-to-end distributed tracing across SOAP API and Service Bus worker.
    /// </summary>
    public string CorrelationId { get; set; } = string.Empty;

    /// <summary>
    /// UTC timestamp when the transfer request message was created.
    /// </summary>
    public DateTime CreatedAt { get; set; }
}

