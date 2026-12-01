using BankConnect.Abstractions.Models;
using BankConnect.Data;
using BankConnect.Data.Repositories;
using Xunit;

namespace BankConnect.Tests.Data;

public class CustomerRepositoryTests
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

    [Fact]
    public async Task CreateAsync_PersistsCustomer_AndGetByIdReturnsIt()
    {
        var options = DataTestDatabase.CreateOptions();
        var customer = NewCustomer($"ada.{Guid.NewGuid():N}@example.com");

        await using (var db = new BankConnectDbContext(options))
        {
            var created = await new CustomerRepository(db).CreateAsync(customer);

            Assert.Equal(customer.CustomerId, created.CustomerId);
            Assert.Equal(customer.Email, created.Email);
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var loaded = await new CustomerRepository(db).GetByIdAsync(customer.CustomerId);

            Assert.NotNull(loaded);
            Assert.Equal(customer.CustomerId, loaded!.CustomerId);
            Assert.Equal("Ada", loaded.FirstName);
            Assert.Equal("Lovelace", loaded.LastName);
            Assert.Equal(customer.Email, loaded.Email);
            Assert.Equal(customer.PhoneNumber, loaded.PhoneNumber);
            Assert.Equal(customer.CreatedAt, loaded.CreatedAt);
            Assert.Equal(customer.UpdatedAt, loaded.UpdatedAt);
        }
    }

    [Fact]
    public async Task GetByEmailAsync_IsCaseInsensitive_AndReturnsNullForUnknown()
    {
        var options = DataTestDatabase.CreateOptions();
        var customer = NewCustomer($"Mixed.Case.{Guid.NewGuid():N}@Example.COM");

        await using (var db = new BankConnectDbContext(options))
        {
            await new CustomerRepository(db).CreateAsync(customer);

            var repository = new CustomerRepository(db);

            var lowercase = await repository.GetByEmailAsync(customer.Email.ToLowerInvariant());
            var uppercase = await repository.GetByEmailAsync(customer.Email.ToUpperInvariant());
            var unknown = await repository.GetByEmailAsync($"unknown.{Guid.NewGuid():N}@example.com");

            Assert.NotNull(lowercase);
            Assert.Equal(customer.CustomerId, lowercase!.CustomerId);
            Assert.NotNull(uppercase);
            Assert.Equal(customer.CustomerId, uppercase!.CustomerId);
            Assert.Null(unknown);
        }
    }

    [Fact]
    public async Task UpdateAsync_UpdatesEditableFields_AndPersists()
    {
        var options = DataTestDatabase.CreateOptions();
        var customer = NewCustomer($"update.{Guid.NewGuid():N}@example.com");
        var updatedAt = customer.CreatedAt.AddHours(1);

        await using (var db = new BankConnectDbContext(options))
        {
            await new CustomerRepository(db).CreateAsync(customer);
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var changes = NewCustomer(customer.Email);
            changes.CustomerId = customer.CustomerId;
            changes.FirstName = "Grace";
            changes.LastName = "Hopper";
            changes.Email = $"grace.{Guid.NewGuid():N}@example.com";
            changes.PhoneNumber = "+15550000002";
            changes.CreatedAt = customer.CreatedAt.AddYears(5);
            changes.UpdatedAt = updatedAt;

            var updated = await new CustomerRepository(db).UpdateAsync(changes);

            Assert.NotNull(updated);
            Assert.Equal("Grace", updated!.FirstName);
            Assert.Equal("Hopper", updated.LastName);
            Assert.Equal(changes.Email, updated.Email);
            Assert.Equal(changes.PhoneNumber, updated.PhoneNumber);
            Assert.Equal(updatedAt, updated.UpdatedAt);
            Assert.Equal(customer.CreatedAt, updated.CreatedAt);
        }

        await using (var db = new BankConnectDbContext(options))
        {
            var loaded = await new CustomerRepository(db).GetByIdAsync(customer.CustomerId);

            Assert.NotNull(loaded);
            Assert.Equal("Grace", loaded!.FirstName);
            Assert.Equal("Hopper", loaded.LastName);
            Assert.Equal(customer.CreatedAt, loaded.CreatedAt);
            Assert.Equal(updatedAt, loaded.UpdatedAt);
            Assert.Equal("+15550000002", loaded.PhoneNumber);
        }
    }

    [Fact]
    public async Task UpdateAsync_UnknownCustomerId_ReturnsNull()
    {
        var options = DataTestDatabase.CreateOptions();
        var missing = NewCustomer($"missing.{Guid.NewGuid():N}@example.com");

        await using var db = new BankConnectDbContext(options);

        var updated = await new CustomerRepository(db).UpdateAsync(missing);

        Assert.Null(updated);
        Assert.Empty(db.Customers);
    }
}
