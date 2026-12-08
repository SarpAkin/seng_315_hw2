using BankConnect.Abstractions.Models;
using Microsoft.EntityFrameworkCore;

namespace BankConnect.Data;

/// <summary>
/// EF Core context for BankConnect persistence. The shared abstraction DTOs are used directly as
/// the entity types; all mapping is configured with the Fluent API so
/// <c>BankConnect.Abstractions</c> stays free of EF Core and serialization attributes.
/// </summary>
public class BankConnectDbContext : DbContext
{
    public BankConnectDbContext(DbContextOptions<BankConnectDbContext> options)
        : base(options)
    {
    }

    public DbSet<CustomerDto> Customers => Set<CustomerDto>();

    public DbSet<AccountDto> Accounts => Set<AccountDto>();

    public DbSet<TransactionDto> Transactions => Set<TransactionDto>();

    public DbSet<CustomerCredentialDto> CustomerCredentials => Set<CustomerCredentialDto>();

    public DbSet<SeedHistory> SeedHistory => Set<SeedHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<CustomerDto>(entity =>
        {
            entity.ToTable("Customers");
            entity.HasKey(c => c.CustomerId);
            entity.Property(c => c.CustomerId).ValueGeneratedNever();// id asssignments are not a concern of data layer
            entity.Property(c => c.FirstName).HasMaxLength(100).IsRequired();
            entity.Property(c => c.LastName).HasMaxLength(100).IsRequired();
            entity.Property(c => c.Email).HasMaxLength(320).IsRequired();
            entity.Property(c => c.PhoneNumber).HasMaxLength(32).IsRequired();
            entity.HasIndex(c => c.Email).IsUnique();
        });

        modelBuilder.Entity<CustomerCredentialDto>(entity =>
        {
            entity.ToTable("CustomerCredentials");
            entity.HasKey(c => c.CustomerId);
            entity.Property(c => c.CustomerId).ValueGeneratedNever();
            entity.Property(c => c.PasswordHash).HasMaxLength(512).IsRequired();
            entity.HasOne<CustomerDto>()
                .WithOne()
                .HasForeignKey<CustomerCredentialDto>(c => c.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AccountDto>(entity =>
        {
            entity.ToTable("Accounts");
            entity.HasKey(a => a.AccountId);
            entity.Property(a => a.AccountId).ValueGeneratedNever(); // id asssignments are not a concern of data layer
            entity.Property(a => a.Iban).HasMaxLength(34).IsRequired();
            entity.Property(a => a.Currency).HasMaxLength(3).IsRequired();
            entity.Property(a => a.Balance).HasPrecision(18, 2).IsConcurrencyToken();
            entity.Property(a => a.Status).HasMaxLength(20).IsRequired();
            entity.HasIndex(a => a.Iban).IsUnique();
            entity.HasIndex(a => a.CustomerId);
            entity.HasOne<CustomerDto>()
                .WithMany()
                .HasForeignKey(a => a.CustomerId)
                .OnDelete(DeleteBehavior.Restrict); // prevents deleting customers with existing accounts
        });

        modelBuilder.Entity<TransactionDto>(entity =>
        {
            entity.ToTable("Transactions");
            entity.HasKey(t => t.TransactionId);
            entity.Property(t => t.TransactionId).ValueGeneratedNever();// id asssignments are not a concern of data layer
            entity.Property(t => t.IdempotencyKey).HasMaxLength(36).IsRequired();
            entity.Property(t => t.FromIban).HasMaxLength(34).IsRequired();
            entity.Property(t => t.ToIban).HasMaxLength(34).IsRequired();
            entity.Property(t => t.Amount).HasPrecision(18, 2);
            entity.Property(t => t.Currency).HasMaxLength(3).IsRequired();
            entity.Property(t => t.Description).HasMaxLength(500);
            entity.Property(t => t.Status).HasMaxLength(20).IsRequired().IsConcurrencyToken();
            entity.Property(t => t.FailureReason).HasMaxLength(500);
            entity.HasIndex(t => t.IdempotencyKey).IsUnique();
            entity.HasIndex(t => t.FromIban);
            entity.HasIndex(t => t.ToIban);
            entity.HasIndex(t => t.CreatedAt);
        });

        modelBuilder.Entity<SeedHistory>(entity =>
        {
            entity.ToTable("SeedHistory");
            entity.HasKey(s => s.Name);
            entity.Property(s => s.Name).HasMaxLength(100).IsRequired().ValueGeneratedNever();
            entity.Property(s => s.AppliedAt).IsRequired();
        });
    }
}
