using System.Collections.Concurrent;
using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;

namespace BankConnect.Api.Stubs;

/// <summary>
/// Thread-safe in-memory stub implementation of <see cref="ICustomerRepository"/> pre-seeded with demo customers.
/// </summary>
public class InMemoryCustomerRepository : ICustomerRepository
{
    public static readonly Guid DemoCustomer1Id = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid DemoCustomer2Id = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly ConcurrentDictionary<Guid, CustomerDto> _customers = new();
    private readonly ICustomerCredentialRepository? _credentialRepository;
    private readonly object _syncLock = new();

    public InMemoryCustomerRepository(ICustomerCredentialRepository? credentialRepository = null)
    {
        _credentialRepository = credentialRepository;

        var seedTime = new DateTime(2026, 1, 15, 9, 0, 0, DateTimeKind.Utc);

        _customers[DemoCustomer1Id] = new CustomerDto
        {
            CustomerId = DemoCustomer1Id,
            FirstName = "Ayse",
            LastName = "Yilmaz",
            Email = "ayse.yilmaz@bankconnect.example",
            PhoneNumber = "+905551112233",
            CreatedAt = seedTime,
            UpdatedAt = seedTime
        };

        _customers[DemoCustomer2Id] = new CustomerDto
        {
            CustomerId = DemoCustomer2Id,
            FirstName = "Mehmet",
            LastName = "Kaya",
            Email = "mehmet.kaya@bankconnect.example",
            PhoneNumber = "+905554445566",
            CreatedAt = seedTime,
            UpdatedAt = seedTime
        };
    }

    public Task<CustomerDto> CreateAsync(CustomerDto customer, CancellationToken ct = default)
    {
        var copy = Clone(customer);
        _customers[copy.CustomerId] = copy;
        return Task.FromResult(Clone(copy));
    }

    public async Task<CustomerDto> CreateWithCredentialsAsync(
        CustomerDto customer,
        CustomerCredentialDto credential,
        CancellationToken ct = default)
    {
        if (credential.CustomerId != customer.CustomerId)
        {
            throw new ArgumentException(
                "Credential CustomerId must match the customer CustomerId.",
                nameof(credential));
        }

        if (_credentialRepository is null)
        {
            throw new InvalidOperationException(
                "The in-memory customer repository was created without a credential repository, " +
                "so it cannot persist credentials.");
        }

        var copy = Clone(customer);

        lock (_syncLock)
        {
            _customers[copy.CustomerId] = copy;
        }

        try
        {
            await _credentialRepository.CreateAsync(credential, ct);
        }
        catch
        {
            // Best-effort rollback so the in-memory store cannot be left with a customer that has
            // no credentials (the real repository gets this from the single SaveChanges transaction).
            _customers.TryRemove(copy.CustomerId, out _);
            throw;
        }

        return Clone(copy);
    }

    public Task<CustomerDto?> GetByIdAsync(Guid customerId, CancellationToken ct = default)
    {
        return Task.FromResult(_customers.TryGetValue(customerId, out var customer) ? Clone(customer) : null);
    }

    public Task<CustomerDto?> GetByEmailAsync(string email, CancellationToken ct = default)
    {
        var match = _customers.Values.FirstOrDefault(
            c => string.Equals(c.Email, email, StringComparison.OrdinalIgnoreCase));
        return Task.FromResult(match is not null ? Clone(match) : null);
    }

    public Task<CustomerDto?> UpdateAsync(CustomerDto customer, CancellationToken ct = default)
    {
        if (!_customers.ContainsKey(customer.CustomerId))
        {
            return Task.FromResult<CustomerDto?>(null);
        }

        var copy = Clone(customer);
        _customers[copy.CustomerId] = copy;
        return Task.FromResult<CustomerDto?>(Clone(copy));
    }

    private static CustomerDto Clone(CustomerDto src) => new()
    {
        CustomerId = src.CustomerId,
        FirstName = src.FirstName,
        LastName = src.LastName,
        Email = src.Email,
        PhoneNumber = src.PhoneNumber,
        CreatedAt = src.CreatedAt,
        UpdatedAt = src.UpdatedAt
    };
}

