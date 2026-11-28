namespace BankConnect.Abstractions.Models;

/// <summary>
/// Filter criteria for querying transaction history by CustomerId or IBAN,
/// with optional date range and status filters.
/// </summary>
public class TransactionHistoryFilterDto
{
    /// <summary>
    /// Optional customer ID to retrieve transactions across all accounts owned by the customer.
    /// Either <see cref="CustomerId"/> or <see cref="Iban"/> must be provided.
    /// </summary>
    public Guid? CustomerId { get; set; }

    /// <summary>
    /// Optional account IBAN to retrieve transactions where the account is sender or receiver.
    /// Either <see cref="CustomerId"/> or <see cref="Iban"/> must be provided.
    /// </summary>
    public string? Iban { get; set; }

    /// <summary>
    /// Optional inclusive UTC start date filter.
    /// </summary>
    public DateTime? FromDate { get; set; }

    /// <summary>
    /// Optional inclusive UTC end date filter.
    /// </summary>
    public DateTime? ToDate { get; set; }

    /// <summary>
    /// Optional transaction status filter (PENDING, COMPLETED, FAILED).
    /// </summary>
    public string? Status { get; set; }
}

