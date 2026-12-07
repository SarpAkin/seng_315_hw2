using BankConnect.Abstractions.Models;

namespace BankConnect.Abstractions.Interfaces;

/// <summary>
/// Data layer contract for managing customer records.
/// To be implemented by the Data team using Entity Framework Core.
/// </summary>
public interface ICustomerRepository
{
    /// <summary>
    /// Creates a new customer record in the data store.
    /// </summary>
    /// <param name="customer">Customer data to persist.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The persisted <see cref="CustomerDto"/>.</returns>
    Task<CustomerDto> CreateAsync(CustomerDto customer, CancellationToken ct = default);

    /// <summary>
    /// Atomically creates a customer together with their credential record.
    /// </summary>
    /// <param name="customer">Customer data to persist.</param>
    /// <param name="credential">Credential data to persist; its <c>CustomerId</c> must match the customer.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The persisted <see cref="CustomerDto"/>.</returns>
    Task<CustomerDto> CreateWithCredentialsAsync(CustomerDto customer, CustomerCredentialDto credential, CancellationToken ct = default);

    /// <summary>
    /// Retrieves a customer by their unique identifier.
    /// </summary>
    /// <param name="customerId">Unique customer identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The matching <see cref="CustomerDto"/>, or <c>null</c> if not found.</returns>
    Task<CustomerDto?> GetByIdAsync(Guid customerId, CancellationToken ct = default);

    /// <summary>
    /// Retrieves a customer by their email address (case-insensitive).
    /// </summary>
    /// <param name="email">Customer email address.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The matching <see cref="CustomerDto"/>, or <c>null</c> if not found.</returns>
    Task<CustomerDto?> GetByEmailAsync(string email, CancellationToken ct = default);

    /// <summary>
    /// Updates an existing customer's profile information.
    /// </summary>
    /// <param name="customer">Updated customer data.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated <see cref="CustomerDto"/>, or <c>null</c> if the customer does not exist.</returns>
    Task<CustomerDto?> UpdateAsync(CustomerDto customer, CancellationToken ct = default);
}

