namespace BankConnect.Abstractions.Models;

/// <summary>
/// Credential record for a customer. Kept separate from <see cref="CustomerDto"/> so password
/// hashes are never exposed through customer responses or the SOAP contracts.
/// </summary>
public class CustomerCredentialDto
{
    /// <summary>
    /// Identifier of the customer that owns these credentials. Also the primary key.
    /// </summary>
    public Guid CustomerId { get; set; }

    /// <summary>
    /// Password hash produced by ASP.NET Core Identity's <c>PasswordHasher</c>.
    /// </summary>
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>
    /// UTC timestamp when the credential record was created.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// UTC timestamp when the credential record was last updated.
    /// </summary>
    public DateTime UpdatedAt { get; set; }
}
