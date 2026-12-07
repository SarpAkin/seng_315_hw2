using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using BankConnect.Api.Auth;
using BankConnect.Api.Contracts;
using BankConnect.Api.Faults;
using BankConnect.Api.Services;
using BankConnect.Api.Stubs;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BankConnect.Tests;

public class TransferServiceTests
{
    private static (
        TransferService Service,
        InMemoryCustomerRepository CustomerRepo,
        InMemoryAccountRepository AccountRepo,
        InMemoryTransactionRepository TransactionRepo,
        LoggingTransferRequestPublisher Publisher) CreateSut()
    {
        var customerRepo = new InMemoryCustomerRepository();
        var accountRepo = new InMemoryAccountRepository();
        var transactionRepo = new InMemoryTransactionRepository(accountRepo);
        var publisher = new LoggingTransferRequestPublisher(NullLogger<LoggingTransferRequestPublisher>.Instance);
        var currentCustomerAccessor = new FakeCurrentCustomerAccessor();
        var service = new TransferService(
            transactionRepo,
            accountRepo,
            customerRepo,
            publisher,
            currentCustomerAccessor,
            NullLogger<TransferService>.Instance);

        return (service, customerRepo, accountRepo, transactionRepo, publisher);
    }

    [Fact]
    public async Task TransferMoney_ValidRequest_CreatesPendingTransaction_PublishesMessage_AndDoesNotMoveBalance()
    {
        var (service, _, accountRepo, transactionRepo, publisher) = CreateSut();

        var fromBefore = await accountRepo.GetByIbanAsync(InMemoryAccountRepository.DemoAccount1TryIban);
        var toBefore = await accountRepo.GetByIbanAsync(InMemoryAccountRepository.DemoAccount2TryIban);
        Assert.NotNull(fromBefore);
        Assert.NotNull(toBefore);

        var idempotencyKey = Guid.NewGuid().ToString("D");
        var request = new TransferMoneyRequest
        {
            IdempotencyKey = idempotencyKey,
            FromIban = InMemoryAccountRepository.DemoAccount1TryIban,
            ToIban = InMemoryAccountRepository.DemoAccount2TryIban,
            Amount = 750.25m,
            Currency = "TRY",
            Description = "Tuition payment"
        };

        var response = await service.TransferMoneyAsync(request);

        Assert.NotNull(response);
        Assert.Equal("PENDING", response.Status);
        Assert.True(Guid.TryParse(response.TransactionId, out var txId));

        // Verify persisted transaction is PENDING
        var storedTx = await transactionRepo.GetByIdAsync(txId);
        Assert.NotNull(storedTx);
        Assert.Equal("PENDING", storedTx!.Status);
        Assert.Equal(750.25m, storedTx.Amount);

        // Verify account balances were NOT changed by the SOAP API layer
        var fromAfter = await accountRepo.GetByIbanAsync(InMemoryAccountRepository.DemoAccount1TryIban);
        var toAfter = await accountRepo.GetByIbanAsync(InMemoryAccountRepository.DemoAccount2TryIban);
        Assert.Equal(fromBefore!.Balance, fromAfter!.Balance);
        Assert.Equal(toBefore!.Balance, toAfter!.Balance);

        // Verify message was published once to ITransferRequestPublisher
        var published = Assert.Single(publisher.PublishedMessages);
        Assert.Equal(txId, published.TransactionId);
        Assert.Equal(idempotencyKey, published.IdempotencyKey);
        Assert.Equal(750.25m, published.Amount);
        Assert.Equal("TRY", published.Currency);
    }

    [Fact]
    public async Task TransferMoney_SameIdempotencyKeySentTwice_ReturnsExistingTransactionId_WithoutDuplicatePublish()
    {
        var (service, _, _, _, publisher) = CreateSut();
        var idempotencyKey = Guid.NewGuid().ToString("D");

        var request = new TransferMoneyRequest
        {
            IdempotencyKey = idempotencyKey,
            FromIban = InMemoryAccountRepository.DemoAccount1TryIban,
            ToIban = InMemoryAccountRepository.DemoAccount2TryIban,
            Amount = 250.00m,
            Currency = "TRY",
            Description = "Idempotent transfer test"
        };

        var firstResponse = await service.TransferMoneyAsync(request);
        var secondResponse = await service.TransferMoneyAsync(request);

        Assert.Equal(firstResponse.TransactionId, secondResponse.TransactionId);
        Assert.Equal("PENDING", secondResponse.Status);
        Assert.Single(publisher.PublishedMessages);
    }

    [Fact]
    public async Task TransferMoney_NonExistentSourceAccount_ThrowsAccountNotFoundFault()
    {
        var (service, _, _, _, publisher) = CreateSut();

        var request = new TransferMoneyRequest
        {
            IdempotencyKey = Guid.NewGuid().ToString("D"),
            FromIban = "TR330006109999999999999999",
            ToIban = InMemoryAccountRepository.DemoAccount2TryIban,
            Amount = 100.00m,
            Currency = "TRY"
        };

        var ex = await Assert.ThrowsAsync<BankFaultException>(() => service.TransferMoneyAsync(request));
        Assert.Equal(BankFaultCodes.AccountNotFound, ex.Code);
        Assert.Empty(publisher.PublishedMessages);
    }

    [Fact]
    public async Task GetTransferStatus_And_GetTransactionHistory_ReturnExpectedTransactions()
    {
        var (service, _, _, _, _) = CreateSut();

        var statusResponse = await service.GetTransferStatusAsync(new GetTransferStatusRequest
        {
            TransactionId = InMemoryTransactionRepository.DemoCompletedTransactionId.ToString("D")
        });

        Assert.Equal("COMPLETED", statusResponse.Status);

        var historyResponse = await service.GetTransactionHistoryAsync(new GetTransactionHistoryRequest
        {
            CustomerId = InMemoryCustomerRepository.DemoCustomer1Id.ToString("D"),
            Status = "COMPLETED"
        });

        Assert.NotEmpty(historyResponse.Transactions);
        Assert.Contains(
            historyResponse.Transactions,
            t => t.TransactionId == InMemoryTransactionRepository.DemoCompletedTransactionId.ToString("D"));
    }

    [Fact]
    public async Task TransferMoney_SourceAccountBelongsToAnotherCustomer_ThrowsForbidden()
    {
        var (service, _, _, _, publisher) = CreateSut();

        var request = new TransferMoneyRequest
        {
            IdempotencyKey = Guid.NewGuid().ToString("D"),
            FromIban = InMemoryAccountRepository.DemoAccount2TryIban,
            ToIban = InMemoryAccountRepository.DemoAccount1TryIban,
            Amount = 100.00m,
            Currency = "TRY"
        };

        var ex = await Assert.ThrowsAsync<BankFaultException>(() => service.TransferMoneyAsync(request));
        Assert.Equal(BankFaultCodes.Forbidden, ex.Code);
        Assert.Empty(publisher.PublishedMessages);
    }

    [Fact]
    public async Task TransferMoney_IdempotencyKeyOwnedByAnotherCustomer_ThrowsDuplicateRequestWithoutLeakingTransactionId()
    {
        var (service, _, _, transactionRepo, publisher) = CreateSut();
        var idempotencyKey = Guid.NewGuid().ToString("D");
        var now = DateTime.UtcNow;

        await transactionRepo.CreatePendingAsync(new TransactionDto
        {
            TransactionId = Guid.NewGuid(),
            IdempotencyKey = idempotencyKey,
            FromIban = InMemoryAccountRepository.DemoAccount2TryIban,
            ToIban = InMemoryAccountRepository.DemoAccount1TryIban,
            Amount = 25.00m,
            Currency = "TRY",
            Status = "PENDING",
            CreatedAt = now,
            UpdatedAt = now
        });

        var request = new TransferMoneyRequest
        {
            IdempotencyKey = idempotencyKey,
            FromIban = InMemoryAccountRepository.DemoAccount1TryIban,
            ToIban = InMemoryAccountRepository.DemoAccount2TryIban,
            Amount = 25.00m,
            Currency = "TRY"
        };

        var ex = await Assert.ThrowsAsync<BankFaultException>(() => service.TransferMoneyAsync(request));
        Assert.Equal(BankFaultCodes.DuplicateRequest, ex.Code);
        Assert.DoesNotContain(idempotencyKey, ex.Message);
        Assert.Empty(publisher.PublishedMessages);
    }

    [Fact]
    public async Task GetTransferStatus_UnknownTransaction_ReturnsTransactionNotFound()
    {
        var (service, _, _, _, _) = CreateSut();

        var ex = await Assert.ThrowsAsync<BankFaultException>(
            () => service.GetTransferStatusAsync(new GetTransferStatusRequest
            {
                TransactionId = Guid.NewGuid().ToString("D")
            }));

        Assert.Equal(BankFaultCodes.TransactionNotFound, ex.Code);
    }

    private sealed class FakeCurrentCustomerAccessor : ICurrentCustomerAccessor
    {
        public Guid RequireCustomerId() => InMemoryCustomerRepository.DemoCustomer1Id;
    }
}

