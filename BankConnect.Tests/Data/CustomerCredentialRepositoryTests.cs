using BankConnect.Abstractions.Models;
using BankConnect.Data;
using BankConnect.Data.Repositories;
using Xunit;

namespace BankConnect.Tests.Data;

public class CustomerCredentialRepositoryTests
{
    private static CustomerDto NewCustomer(string email)
    {
        var now = DateTime.UtcNow;

        return new CustomerDto
        {
            CustomerId = Guid.NewGuid(),
            FirstName = "Ada",
            LastName = "Lovelace",
            Email = email,
            PhoneNumber = "+15550000001",
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    private static CustomerCredentialDto NewCredential(Guid customerId, string passwordHash)
    {
        var now = DateTime.UtcNow;

        return new CustomerCredentialDto
        {
            CustomerId = customerId,
            PasswordHash = passwordHash,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    [Fact]
    public async Task CreateAsync_PersistsCredential_AndGetByCustomerIdReturnsIt()
    {
        var options = DataTestDatabase.CreateOptions();
        var customer = NewCustomer($"credential.{Guid.NewGuid():N}@example.com");
        var credential = NewCredential(customer.CustomerId, "hash-one");

        await using (var db = new BankConnectDbContext(options))
        {
            await new CustomerRepository(db).CreateAsync(customer);
            var created = await new CustomerCredentialRepository(db).CreateAsync(credential);

            Assert.Equal(credential.CustomerId, created.CustomerId);
            Assert.Equal("hash-one", created.PasswordHash);
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var loaded = await new CustomerCredentialRepository(db).GetByCustomerIdAsync(customer.CustomerId);

            Assert.NotNull(loaded);
            Assert.Equal("hash-one", loaded!.PasswordHash);
            Assert.Equal(credential.CreatedAt, loaded.CreatedAt);
        }
    }

    [Fact]
    public async Task GetByCustomerIdAsync_UnknownCustomer_ReturnsNull()
    {
        var options = DataTestDatabase.CreateOptions();

        await using var db = new BankConnectDbContext(options);

        var loaded = await new CustomerCredentialRepository(db).GetByCustomerIdAsync(Guid.NewGuid());

        Assert.Null(loaded);
    }

    [Fact]
    public async Task UpdateHashAsync_ReplacesHashAndTimestamp()
    {
        var options = DataTestDatabase.CreateOptions();
        var customer = NewCustomer($"rehash.{Guid.NewGuid():N}@example.com");
        var credential = NewCredential(customer.CustomerId, "old-hash");
        var updatedAt = credential.UpdatedAt.AddHours(1);

        await using (var db = new BankConnectDbContext(options))
        {
            await new CustomerRepository(db).CreateAsync(customer);
            await new CustomerCredentialRepository(db).CreateAsync(credential);
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var updated = await new CustomerCredentialRepository(db)
                .UpdateHashAsync(customer.CustomerId, "new-hash", updatedAt);

            Assert.NotNull(updated);
            Assert.Equal("new-hash", updated!.PasswordHash);
            Assert.Equal(updatedAt, updated.UpdatedAt);
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var loaded = await new CustomerCredentialRepository(db).GetByCustomerIdAsync(customer.CustomerId);

            Assert.NotNull(loaded);
            Assert.Equal("new-hash", loaded!.PasswordHash);
            Assert.Equal(updatedAt, loaded.UpdatedAt);
        }
    }

    [Fact]
    public async Task UpdateHashAsync_UnknownCredential_ReturnsNull()
    {
        var options = DataTestDatabase.CreateOptions();

        await using var db = new BankConnectDbContext(options);

        var updated = await new CustomerCredentialRepository(db)
            .UpdateHashAsync(Guid.NewGuid(), "new-hash", DateTime.UtcNow);

        Assert.Null(updated);
    }

    [Fact]
    public async Task CreateWithCredentialsAsync_PersistsCustomerAndCredential()
    {
        var options = DataTestDatabase.CreateOptions();
        var customer = NewCustomer($"atomic.{Guid.NewGuid():N}@example.com");
        var credential = NewCredential(customer.CustomerId, "hash-atomic");

        await using (var db = new BankConnectDbContext(options))
        {
            var created = await new CustomerRepository(db).CreateWithCredentialsAsync(customer, credential);

            Assert.Equal(customer.CustomerId, created.CustomerId);
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var loadedCustomer = await new CustomerRepository(db).GetByIdAsync(customer.CustomerId);
            var loadedCredential = await new CustomerCredentialRepository(db).GetByCustomerIdAsync(customer.CustomerId);

            Assert.NotNull(loadedCustomer);
            Assert.NotNull(loadedCredential);
            Assert.Equal("hash-atomic", loadedCredential!.PasswordHash);
        }
    }

    [Fact]
    public async Task CreateWithCredentialsAsync_MismatchedCustomerIds_Throws()
    {
        var options = DataTestDatabase.CreateOptions();
        var customer = NewCustomer($"mismatch.{Guid.NewGuid():N}@example.com");
        var credential = NewCredential(Guid.NewGuid(), "hash-mismatch");

        await using var db = new BankConnectDbContext(options);

        await Assert.ThrowsAsync<ArgumentException>(
            () => new CustomerRepository(db).CreateWithCredentialsAsync(customer, credential));
        Assert.Empty(db.Customers);
        Assert.Empty(db.CustomerCredentials);
    }
}
