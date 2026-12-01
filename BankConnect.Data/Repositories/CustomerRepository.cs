using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using Microsoft.EntityFrameworkCore;

namespace BankConnect.Data.Repositories;

/// <summary>
/// EF Core implementation of <see cref="ICustomerRepository"/>.
/// </summary>
public class CustomerRepository : ICustomerRepository
{
    private readonly BankConnectDbContext _context;

    public CustomerRepository(BankConnectDbContext context)
    {
        _context = context;
    }

    public async Task<CustomerDto> CreateAsync(CustomerDto customer, CancellationToken ct = default)
    {
        _context.Customers.Add(customer);
        await _context.SaveChangesAsync(ct);
        _context.Entry(customer).State = EntityState.Detached;

        return customer;
    }

    public Task<CustomerDto?> GetByIdAsync(Guid customerId, CancellationToken ct = default)
    {
        return _context.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CustomerId == customerId, ct);
    }

    public Task<CustomerDto?> GetByEmailAsync(string email, CancellationToken ct = default)
    {
        var normalizedEmail = email.ToLowerInvariant();

        return _context.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Email.ToLower() == normalizedEmail, ct);
    }

    public async Task<CustomerDto?> UpdateAsync(CustomerDto customer, CancellationToken ct = default)
    {
        var existing = await _context.Customers
            .FirstOrDefaultAsync(c => c.CustomerId == customer.CustomerId, ct);

        if (existing is null)
        {
            return null;
        }

        existing.FirstName = customer.FirstName;
        existing.LastName = customer.LastName;
        existing.Email = customer.Email;
        existing.PhoneNumber = customer.PhoneNumber;
        existing.UpdatedAt = customer.UpdatedAt;

        await _context.SaveChangesAsync(ct);
        _context.Entry(existing).State = EntityState.Detached;

        return existing;
    }
}
