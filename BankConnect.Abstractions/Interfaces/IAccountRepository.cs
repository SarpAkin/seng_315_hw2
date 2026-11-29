using BankConnect.Abstractions.Models;

namespace BankConnect.Abstractions.Interfaces;

/// <summary>
/// Data layer contract for managing bank accounts.
/// To be implemented by the Data team using Entity Framework Core.
/// </summary>
public interface IAccountRepository
{
    /// <summary>
    /// Creates a new bank account in the data store.
    /// </summary>
    /// <param name="account">Account data to persist.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created <see cref="AccountDto"/>.</returns>
    Task<AccountDto> CreateAsync(AccountDto account, CancellationToken ct = default);

    /// <summary>
    /// Retrieves an account by its IBAN.
    /// </summary>
    /// <param name="iban">Normalized IBAN string.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The matching <see cref="AccountDto"/>, or <c>null</c> if not found.</returns>
    Task<AccountDto?> GetByIbanAsync(string iban, CancellationToken ct = default);

    /// <summary>
    /// Retrieves all accounts belonging to a specific customer.
    /// </summary>
    /// <param name="customerId">Customer unique identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A read-only list of <see cref="AccountDto"/> owned by the customer.</returns>
    Task<IReadOnlyList<AccountDto>> GetByCustomerIdAsync(Guid customerId, CancellationToken ct = default);
}

