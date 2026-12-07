using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using Microsoft.EntityFrameworkCore;

namespace BankConnect.Data.Repositories;

/// <summary>
/// EF Core implementation of <see cref="ICustomerCredentialRepository"/>. Reads are detached and
/// writes return detached copies, matching the other repositories in this layer.
/// </summary>
public class CustomerCredentialRepository : ICustomerCredentialRepository
{
    private readonly BankConnectDbContext _context;

    public CustomerCredentialRepository(BankConnectDbContext context)
    {
        _context = context;
    }

    public Task<CustomerCredentialDto?> GetByCustomerIdAsync(Guid customerId, CancellationToken ct = default)
    {
        return _context.CustomerCredentials
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CustomerId == customerId, ct);
    }

    public async Task<CustomerCredentialDto> CreateAsync(CustomerCredentialDto credential, CancellationToken ct = default)
    {
        _context.CustomerCredentials.Add(credential);
        await _context.SaveChangesAsync(ct);
        _context.Entry(credential).State = EntityState.Detached;

        return credential;
    }

    public async Task<CustomerCredentialDto?> UpdateHashAsync(
        Guid customerId,
        string passwordHash,
        DateTime updatedAt,
        CancellationToken ct = default)
    {
        var existing = await _context.CustomerCredentials
            .FirstOrDefaultAsync(c => c.CustomerId == customerId, ct);

        if (existing is null)
        {
            return null;
        }

        existing.PasswordHash = passwordHash;
        existing.UpdatedAt = updatedAt;

        await _context.SaveChangesAsync(ct);
        _context.Entry(existing).State = EntityState.Detached;

        return existing;
    }
}
