namespace BankConnect.Abstractions.Models;

/// <summary>
/// Data transfer object representing a bank account.
/// </summary>
public class AccountDto
{
    /// <summary>
    /// Unique identifier of the account.
    /// </summary>
    public Guid AccountId { get; set; }

    /// <summary>
    /// Identifier of the customer who owns this account.
    /// </summary>
    public Guid CustomerId { get; set; }

    /// <summary>
    /// International Bank Account Number (IBAN), unique per account.
    /// </summary>
    public string Iban { get; set; } = string.Empty;

    /// <summary>
    /// Three-letter ISO currency code (e.g., TRY, USD, EUR).
    /// </summary>
    public string Currency { get; set; } = string.Empty;

    /// <summary>
    /// Current account balance.
    /// </summary>
    public decimal Balance { get; set; }

    /// <summary>
    /// Account status (e.g., ACTIVE, CLOSED).
    /// </summary>
    public string Status { get; set; } = "ACTIVE";

    /// <summary>
    /// UTC timestamp when the account was opened.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// UTC timestamp when the account balance or metadata was last updated.
    /// </summary>
    public DateTime UpdatedAt { get; set; }
}

