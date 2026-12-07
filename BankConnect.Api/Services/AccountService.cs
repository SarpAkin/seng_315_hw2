using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using BankConnect.Api.Auth;
using BankConnect.Api.Contracts;
using BankConnect.Api.Faults;
using BankConnect.Api.Validation;

namespace BankConnect.Api.Services;

/// <summary>
/// SOAP service implementation for bank account operations.
/// </summary>
public class AccountService : IAccountService
{
    private readonly IAccountRepository _accountRepository;
    private readonly ICustomerRepository _customerRepository;
    private readonly ICurrentCustomerAccessor _currentCustomerAccessor;
    private readonly ILogger<AccountService> _logger;

    public AccountService(
        IAccountRepository accountRepository,
        ICustomerRepository customerRepository,
        ICurrentCustomerAccessor currentCustomerAccessor,
        ILogger<AccountService> logger)
    {
        _accountRepository = accountRepository;
        _customerRepository = customerRepository;
        _currentCustomerAccessor = currentCustomerAccessor;
        _logger = logger;
    }

    public async Task<OpenAccountResponse> OpenAccountAsync(OpenAccountRequest request)
    {
        RequestValidator.EnsureNotNull(request, nameof(OpenAccountRequest));
        var customerId = RequestValidator.ValidateRequiredGuid(request.CustomerId, "CustomerId");
        var currency = RequestValidator.ValidateCurrency(request.Currency);
        RequestValidator.ValidateInitialDeposit(request.InitialDeposit);

        EnsureCallerOwns(customerId);

        var customer = await _customerRepository.GetByIdAsync(customerId);
        if (customer is null)
        {
            throw new BankFaultException(
                BankFaultCodes.CustomerNotFound,
                $"Customer with ID '{customerId}' was not found.");
        }

        var now = DateTime.UtcNow;
        var accountId = Guid.NewGuid();
        var generatedIban = GenerateTurkishIban(accountId);

        var dto = new AccountDto
        {
            AccountId = accountId,
            CustomerId = customerId,
            Iban = generatedIban,
            Currency = currency,
            Balance = request.InitialDeposit,
            Status = "ACTIVE",
            CreatedAt = now,
            UpdatedAt = now
        };

        var created = await _accountRepository.CreateAsync(dto);
        _logger.LogInformation(
            "Opened new {Currency} account {Iban} for customer {CustomerId}",
            created.Currency,
            created.Iban,
            created.CustomerId);

        return new OpenAccountResponse
        {
            Account = MapToContract(created)
        };
    }

    public async Task<GetBalanceResponse> GetBalanceAsync(GetBalanceRequest request)
    {
        RequestValidator.EnsureNotNull(request, nameof(GetBalanceRequest));
        var iban = RequestValidator.ValidateIban(request.Iban, "Iban");

        var account = await _accountRepository.GetByIbanAsync(iban);
        if (account is null)
        {
            throw new BankFaultException(
                BankFaultCodes.AccountNotFound,
                $"Account with IBAN '{iban}' was not found.");
        }

        if (account.CustomerId != _currentCustomerAccessor.RequireCustomerId())
        {
            throw new BankFaultException(
                BankFaultCodes.Forbidden,
                "You are not allowed to access another customer's account.");
        }

        return new GetBalanceResponse
        {
            Iban = account.Iban,
            Balance = account.Balance,
            Currency = account.Currency,
            Status = account.Status,
            UpdatedAt = account.UpdatedAt
        };
    }

    public async Task<GetAccountsByCustomerResponse> GetAccountsByCustomerAsync(GetAccountsByCustomerRequest request)
    {
        RequestValidator.EnsureNotNull(request, nameof(GetAccountsByCustomerRequest));
        var customerId = RequestValidator.ValidateRequiredGuid(request.CustomerId, "CustomerId");

        EnsureCallerOwns(customerId);

        var customer = await _customerRepository.GetByIdAsync(customerId);
        if (customer is null)
        {
            throw new BankFaultException(
                BankFaultCodes.CustomerNotFound,
                $"Customer with ID '{customerId}' was not found.");
        }

        var accounts = await _accountRepository.GetByCustomerIdAsync(customerId);

        return new GetAccountsByCustomerResponse
        {
            CustomerId = customerId.ToString("D"),
            Accounts = accounts.Select(MapToContract).ToList()
        };
    }

    private void EnsureCallerOwns(Guid customerId)
    {
        if (_currentCustomerAccessor.RequireCustomerId() != customerId)
        {
            throw new BankFaultException(
                BankFaultCodes.Forbidden,
                "You are not allowed to access another customer's data.");
        }
    }

    private static string GenerateTurkishIban(Guid seed)
    {
        // Standard 26-char TR IBAN format: TR + 2 check digits + 5 bank code + 1 reserve + 16 account digits
        var numericHash = Math.Abs(BitConverter.ToInt64(seed.ToByteArray(), 0)) % 10000000000000000L;
        return $"TR33000610{numericHash:D16}";
    }

    private static AccountContract MapToContract(AccountDto dto) => new()
    {
        AccountId = dto.AccountId.ToString("D"),
        CustomerId = dto.CustomerId.ToString("D"),
        Iban = dto.Iban,
        Currency = dto.Currency,
        Balance = dto.Balance,
        Status = dto.Status,
        CreatedAt = dto.CreatedAt
    };
}
