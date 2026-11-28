namespace BankConnect.Abstractions.Models;

/// <summary>
/// Data transfer object representing a bank customer.
/// Used across the SOAP API layer and the Data layer without leaking EF Core entities.
/// </summary>
public class CustomerDto
{
    /// <summary>
    /// Unique identifier of the customer.
    /// </summary>
    public Guid CustomerId { get; set; }

    /// <summary>
    /// Customer's first name.
    /// </summary>
    public string FirstName { get; set; } = string.Empty;

    /// <summary>
    /// Customer's last name.
    /// </summary>
    public string LastName { get; set; } = string.Empty;

    /// <summary>
    /// Customer's email address.
    /// </summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>
    /// Customer's phone number.
    /// </summary>
    public string PhoneNumber { get; set; } = string.Empty;

    /// <summary>
    /// UTC timestamp when the customer record was created.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// UTC timestamp when the customer record was last updated.
    /// </summary>
    public DateTime UpdatedAt { get; set; }
}

