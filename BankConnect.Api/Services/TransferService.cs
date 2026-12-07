 32,77üs<-*69 542*0"1asqw^',/*-+/ing BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using BankConnect.Api.Auth;
using BankConnect.Api.Contracts;
using BankConnect.Api.Faults;
using BankConnect.Api.Middleware;
using BankConnect.Api.Validation;

namespace BankConnect.Api.Services;

/// <summary>
/// SOAP service implementation for money transfers and transaction queries.
/// TransferMoney validates inputs, ensures idempotency by IdempotencyKey, verifies the caller owns
/// the source account, persists a PENDING transaction, and publishes a TransferRequestMessage
/// without directly moving account balances.
/// </summary>
public class TransferService : ITransferService
{
    private readonly ITransactionRepository _transactionRepository;
    private readonly IAccountRepository _accountRepository;
    private readonly ICustomerRepository _customerRepository;
    private readonly ITransferRequestPublisher _publisher;
    private readonly ICurrentCustomerAccessor _currentCustomerAccessor;
    private readonly ILogger<TransferService> _logger;

    public TransferService(
        ITransactionRepository transactionRepository,
        IAccountRepository accountRepository,
        ICustomerRepository customerRepository,
        ITransferRequestPublisher publisher,
        ICurrentCustomerAccessor currentCustomerAccessor,
        ILogger<TransferService> logger)
    {
        _transactionRepository = transactionRepository;
        _accountRepository = accountRepository;
        _customerRepository = customerRepository;
        _publisher = publisher;
        _currentCustomerAccessor = currentCustomerAccessor;
        _logger = logger;
    }

    public async Task<TransferMoneyResponse> TransferMoneyAsync(TransferMoneyRequest request)
    {
        // 1. Validate request fields
        RequestValidator.EnsureNotNull(request, nameof(TransferMoneyRequest));
        var idempotencyGuid = RequestValidator.ValidateRequiredGuid(request.IdempotencyKey, "IdempotencyKey");
        var normalizedIdempotencyKey = idempotencyGuid.ToString("D");

        var fromIban = RequestValidator.ValidateIban(request.FromIban, "FromIban");
        var toIban = RequestValidator.ValidateIban(request.ToIban, "ToIban");
        RequestValidator.ValidateDistinctIbans(fromIban, toIban);
        RequestValidator.ValidatePositiveAmount(request.Amount);
        var currency = RequestValidator.ValidateCurrency(request.Currency);

        var callerId = _currentCustomerAccessor.RequireCustomerId();

        // 2. Idempotency check: if the same IdempotencyKey was already processed, return the existing
        //    TransactionId only when the caller owns its source account. Never reveal another
        //    customer's transaction ID.
        var existingTransaction = await _transactionRepository.GetByIdempotencyKeyAsync(normalizedIdempotencyKey);
        if (existingTransaction is not null)
        {
            var existingSource = await _accountRepository.GetByIbanAsync(existingTransaction.FromIban);
            if (existingSource is null || existingSource.CustomerId != callerId)
            {
                throw new BankFaultException(
                    BankFaultCodes.DuplicateRequest,
                    "A transfer with this IdempotencyKey already exists.");
            }

            _logger.LogInformation(
                "Idempotent transfer request detected for IdempotencyKey={IdempotencyKey}. Returning existing TransactionId={TransactionId}",
                normalizedIdempotencyKey,
                existingTransaction.TransactionId);

            return new TransferMoneyResponse
            {
                TransactionId = existingTransaction.TransactionId.ToString("D"),
                Status = existingTransaction.Status,
                CreatedAt = existingTransaction.CreatedAt
            };
        }

        // 3. Verify that both source and destination accounts exist and that the caller owns the source.
        var fromAccount = await _accountRepository.GetByIbanAsync(fromIban);
        if (fromAccount is null)
        {
            throw new BankFaultException(
                BankFaultCodes.AccountNotFound,
                $"Source account with IBAN '{fromIban}' was not found.");
        }

        if (fromAccount.CustomerId != callerId)
        {
            throw new BankFaultException(
                BankFaultCodes.Forbidden,
                "You are not allowed to transfer money from another customer's account.");
        }

        var toAccount = await _accountRepository.GetByIbanAsync(toIban);
        if (toAccount is null)
        {
            throw new BankFaultException(
                BankFaultCodes.AccountNotFound,
                $"Destination account with IBAN '{toIban}' was not found.");
        }

        // 4. Create a PENDING transaction in the data layer (does NOT move money)
        var now = DateTime.UtcNow;
        var pendingTransaction = new TransactionDto
        {
            TransactionId = Guid.NewGuid(),
            IdempotencyKey = normalizedIdempotencyKey,
            FromIban = fromIban,
            ToIban = toIban,
            Amount = request.Amount,
            Currency = currency,
            Description = request.Description?.Trim(),
            Status = "PENDING",
            CreatedAt = now,
            UpdatedAt = now
        };

        var savedTransaction = await _transactionRepository.CreatePendingAsync(pendingTransaction);

        // 5. Publish TransferRequestMessage to the Messaging layer (Azure Service Bus abstraction)
        var correlationId = CorrelationIdMiddleware.CurrentCorrelationId.Value ?? Guid.NewGuid().ToString("D");
        var message = new TransferRequestMessage
        {
            TransactionId = savedTransaction.TransactionId,
            IdempotencyKey = savedTransaction.IdempotencyKey,
            FromIban = savedTransaction.FromIban,
            ToIban = savedTransaction.ToIban,
            Amount = savedTransaction.Amount,
            Currency = savedTransaction.Currency,
            Description = savedTransaction.Description,
            CorrelationId = correlationId,
            CreatedAt = savedTransaction.CreatedAt
        };

        await _publisher.PublishAsync(message);

        _logger.LogInformation(
            "Accepted transfer TransactionId={TransactionId} as PENDING and published TransferRequestMessage (CorrelationId={CorrelationId})",
            savedTransaction.TransactionId,
            correlationId);

        return new TransferMoneyResponse
        {
            TransactionId = savedTransaction.TransactionId.ToString("D"),
            Status = savedTransaction.Status,
            CreatedAt = savedTransaction.CreatedAt
        };
    }

    public async Task<GetTransferStatusResponse> GetTransferStatusAsync(GetTransferStatusRequest request)
    {
        RequestValidator.EnsureNotNull(request, nameof(GetTransferStatusRequest));
        var transactionId = RequestValidator.ValidateRequiredGuid(request.TransactionId, "TransactionId");

        var transaction = await _transactionRepository.GetByIdAsync(transactionId);
        if (transaction is null)
        {
            throw new BankFaultException(
                BankFaultCodes.TransactionNotFound,
                $"Transaction with ID '{transactionId}' was not found.");
        }

        var callerId = _currentCustomerAccessor.RequireCustomerId();
        var sourceAccount = await _accountRepository.GetByIbanAsync(transaction.FromIban);
        var destinationAccount = await _accountRepository.GetByIbanAsync(transaction.ToIban);
        var callerOwnsSource = sourceAccount?.CustomerId == callerId;
        var callerOwnsDestination = destinationAccount?.CustomerId == callerId;

        if (!callerOwnsSource && !callerOwnsDestination)
        {
            throw new BankFaultException(
                BankFaultCodes.Forbidden,
                "You are not allowed to access another customer's transaction.");
        }

        return new GetTransferStatusResponse
        {
            TransactionId = transaction.TransactionId.ToString("D"),
            Status = transaction.Status,
            FailureReason = transaction.FailureReason,
            UpdatedAt = transaction.UpdatedAt
        };
    }

    public async Task<GetTransactionHistoryResponse> GetTransactionHistoryAsync(GetTransactionHistoryRequest request)
    {
        RequestValidator.EnsureNotNull(request, nameof(GetTransactionHistoryRequest));

        var hasCustomerId = !string.IsNullOrWhiteSpace(request.CustomerId);
        var hasIban = !string.IsNullOrWhiteSpace(request.Iban);

        if (!hasCustomerId && !hasIban)
        {
            throw new BankFaultException(
                BankFaultCodes.ValidationError,
                "Either CustomerId or Iban must be provided to query transaction history.");
        }

        var callerId = _currentCustomerAccessor.RequireCustomerId();

        Guid? customerId = null;
        if (hasCustomerId)
        {
            customerId = RequestValidator.ValidateRequiredGuid(request.CustomerId, "CustomerId");

            if (customerId.Value != callerId)
            {
                throw new BankFaultException(
                    BankFaultCodes.Forbidden,
                    "You are not allowed to access another customer's transaction history.");
            }

            var customer = await _customerRepository.GetByIdAsync(customerId.Value);
            if (customer is null)
            {
                throw new BankFaultException(
                    BankFaultCodes.CustomerNotFound,
                    $"Customer with ID '{customerId}' was not found.");
            }
        }

        string? normalizedIban = null;
        if (hasIban)
        {
            normalizedIban = RequestValidator.ValidateIban(request.Iban, "Iban");
            var account = await _accountRepository.GetByIbanAsync(normalizedIban);
            if (account is null)
            {
                throw new BankFaultException(
                    BankFaultCodes.AccountNotFound,
                    $"Account with IBAN '{normalizedIban}' was not found.");
            }

            if (account.CustomerId != callerId)
            {
                throw new BankFaultException(
                    BankFaultCodes.Forbidden,
                    "You are not allowed to access another customer's transaction history.");
            }
        }

        if (request.FromDate.HasValue && request.ToDate.HasValue && request.FromDate > request.ToDate)
        {
            throw new BankFaultException(
                BankFaultCodes.ValidationError,
                "FromDate cannot be later than ToDate.");
        }

        var normalizedStatus = RequestValidator.ValidateOptionalStatus(request.Status);

        var filter = new TransactionHistoryFilterDto
        {
            CustomerId = customerId,
            Iban = normalizedIban,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            Status = normalizedStatus
        };

        var transactions = await _transactionRepository.GetHistoryAsync(filter);

        return new GetTransactionHistoryResponse
        {
            Transactions = transactions.Select(t => new TransactionItemContract
            {
                TransactionId = t.TransactionId.ToString("D"),
                IdempotencyKey = t.IdempotencyKey,
                FromIban = t.FromIban,
                ToIban = t.ToIban,
                Amount = t.Amount,
                Currency = t.Currency,
                Description = t.Description,
                Status = t.Status,
                FailureReason = t.FailureReason,
                CreatedAt = t.CreatedAt
            }).ToList()
        };
    }
}

