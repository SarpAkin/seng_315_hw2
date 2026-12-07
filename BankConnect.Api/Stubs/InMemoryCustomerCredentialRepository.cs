using System.Collections.Concurrent;
using BankConnect.Abstractions;
using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using Microsoft.AspNetCore.Identity;

namespace BankConnect.Api.Stubs;

/// <summary>
/// Thread-safe in-memory stub implementation of <see cref="ICustomerCredentialRepository"/>.
/// Seeds the demo customers with <see cref="DemoCredentials.DemoPassword"/> so stub-mode logins
/// behave like the real data layer.
/// </summary>
public class InMemoryCustomerCredentialRepository : ICustomerCredentialRepository
{
    private readonly ConcurrentDictionary<Guid, CustomerCredentialDto> _credentials = new();
    private readonly IPasswordHasher<CustomerCredentialDto> _passwordHasher;
    private readonly object _syncLock = new();

    public InMemoryCustomerCredentialRepository(IPasswordHasher<CustomerCredentialDto> passwordHasher)
    {
        _passwordHasher = passwordHasher;

        var seedTime = new DateTime(2026, 1, 15, 9, 0, 0, DateTimeKind.Utc);
        SeedCredential(InMemoryCustomerRepository.DemoCustomer1Id, seedTime);
        SeedCredential(InMemoryCustomerRepository.DemoCustomer2Id, seedTime);
    }

    public Task<CustomerCredentialDto?> GetByCustomerIdAsync(Guid customerId, CancellationToken ct = default)
    {
        return Task.FromResult(
            _credentials.TryGetValue(customerId, out var credential) ? Clone(credential) : null);
    }

    public Task<CustomerCredentialDto> CreateAsync(CustomerCredentialDto credential, CancellationToken ct = default)
    {
        var copy = Clone(credential);

        if (!_credentials.TryAdd(copy.CustomerId, copy))
        {
            throw new InvalidOperationException(
                $"Credentials already exist for customer '{copy.CustomerId}'.");
        }

        return Task.FromResult(Clone(copy));
    }

    public Task<CustomerCredentialDto?> UpdateHashAsync(
        Guid customerId,
        string passwordHash,
        DateTime updatedAt,
        CancellationToken ct = default)
    {
        lock (_syncLock)
        {
            if (!_credentials.TryGetValue(customerId, out var existing))
            {
                return Task.FromResult<CustomerCredentialDto?>(null);
            }

            var copy = Clone(existing);
            copy.PasswordHash = passwordHash;
            copy.UpdatedAt = updatedAt;
            _credentials[customerId] = copy;

            return Task.FromResult<CustomerCredentialDto?>(Clone(copy));
        }
    }

    private void SeedCredential(Guid customerId, DateTime seedTime)
    {
        var credential = new CustomerCredentialDto
        {
            CustomerId = customerId,
            CreatedAt = seedTime,
            UpdatedAt = seedTime
        };
        credential.PasswordHash = _passwordHasher.HashPassword(credential, DemoCredentials.DemoPassword);

        _credentials[customerId] = credential;
    }

    private static CustomerCredentialDto Clone(CustomerCredentialDto src) => new()
    {
        CustomerId = src.CustomerId,
        PasswordHash = src.PasswordHash,
        CreatedAt = src.CreatedAt,
        UpdatedAt = src.UpdatedAt
    };
}
