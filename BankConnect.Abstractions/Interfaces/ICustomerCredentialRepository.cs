using BankConnect.Abstractions.Models;

namespace BankConnect.Abstractions.Interfaces;

/// <summary>
/// Data layer contract for customer credentials. Kept separate from <see cref="ICustomerRepository"/>
/// so callers that only need profile data cannot accidentally read or write password hashes.
/// </summary>
public interface ICustomerCredentialRepository
{
    /// <summary>
    /// Retrieves the credential record for a customer.
    /// </summary>
    /// <param name="customerId">Unique customer identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The matching <see cref="CustomerCredentialDto"/>, or <c>null</c> if not found.</returns>
    Task<CustomerCredentialDto?> GetByCustomerIdAsync(Guid customerId, CancellationToken ct = default);

    /// <summary>
    /// Persists a credential record.
    /// </summary>
    /// <param name="credential">Credential data to persist.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The persisted <see cref="CustomerCredentialDto"/>.</returns>
    Task<CustomerCredentialDto> CreateAsync(CustomerCredentialDto credential, CancellationToken ct = default);

    /// <summary>
    /// Replaces a customer's password hash. Used when the hasher reports <c>SuccessRehashNeeded</c>.
    /// </summary>
    /// <param name="customerId">Unique customer identifier.</param>
    /// <param name="passwordHash">New hash produced by the password hasher.</param>
    /// <param name="updatedAt">UTC timestamp of the update.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="CustomerCredentialDto"/>, or <c>null</c> if the credential does not exist.</returns>
    Task<CustomerCredentialDto?> UpdateHashAsync(Guid customerId, string passwordHash, DateTime updatedAt, CancellationToken ct = default);
}
