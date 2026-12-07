using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using BankConnect.Api.Auth;
using BankConnect.Api.Contracts;
using BankConnect.Api.Faults;
using BankConnect.Api.Validation;
using Microsoft.AspNetCore.Identity;

namespace BankConnect.Api.Services;

/// <summary>
/// SOAP service implementation for customer management operations.
/// </summary>
public class CustomerService : ICustomerService
{
    private static readonly string DummyPasswordHash =
        new PasswordHasher<CustomerCredentialDto>().HashPassword(
            new CustomerCredentialDto(),
            "BankConnect-Dummy-Password-1!");

    private readonly ICustomerRepository _customerRepository;
    private readonly ICustomerCredentialRepository _credentialRepository;
    private readonly IPasswordHasher<CustomerCredentialDto> _passwordHasher;
    private readonly IJwtTokenService _tokenService;
    private readonly ICurrentCustomerAccessor _currentCustomerAccessor;
    private readonly ILogger<CustomerService> _logger;

    public CustomerService(
        ICustomerRepository customerRepository,
        ICustomerCredentialRepository credentialRepository,
        IPasswordHasher<CustomerCredentialDto> passwordHasher,
        IJwtTokenService tokenService,
        ICurrentCustomerAccessor currentCustomerAccessor,
        ILogger<CustomerService> logger)
    {
        _customerRepository = customerRepository;
        _credentialRepository = credentialRepository;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _currentCustomerAccessor = currentCustomerAccessor;
        _logger = logger;
    }

    public async Task<CreateCustomerResponse> CreateCustomerAsync(CreateCustomerRequest request)
    {
        RequestValidator.EnsureNotNull(request, nameof(CreateCustomerRequest));
        var firstName = RequestValidator.ValidateRequiredString(request.FirstName, "FirstName");
        var lastName = RequestValidator.ValidateRequiredString(request.LastName, "LastName");
        var email = RequestValidator.ValidateEmail(request.Email);
        var phone = RequestValidator.ValidateRequiredString(request.PhoneNumber, "PhoneNumber");
        var password = RequestValidator.ValidateNewPassword(request.Password);

        var existingCustomer = await _customerRepository.GetByEmailAsync(email);
        if (existingCustomer is not null)
        {
            throw new BankFaultException(
                BankFaultCodes.DuplicateRequest,
                $"A customer with email '{email}' already exists.");
        }

        var now = DateTime.UtcNow;
        var dto = new CustomerDto
        {
            CustomerId = Guid.NewGuid(),
            FirstName = firstName,
            LastName = lastName,
            Email = email,
            PhoneNumber = phone,
            CreatedAt = now,
            UpdatedAt = now
        };

        var credential = new CustomerCredentialDto
        {
            CustomerId = dto.CustomerId,
            CreatedAt = now,
            UpdatedAt = now
        };
        credential.PasswordHash = _passwordHasher.HashPassword(credential, password);

        var created = await _customerRepository.CreateWithCredentialsAsync(dto, credential);
        _logger.LogInformation("Created customer {CustomerId} ({Email})", created.CustomerId, created.Email);

        return new CreateCustomerResponse
        {
            Customer = MapToContract(created)
        };
    }

    public async Task<GetCustomerResponse> GetCustomerAsync(GetCustomerRequest request)
    {
        RequestValidator.EnsureNotNull(request, nameof(GetCustomerRequest));
        var customerId = RequestValidator.ValidateRequiredGuid(request.CustomerId, "CustomerId");

        EnsureCallerOwns(customerId);

        var customer = await _customerRepository.GetByIdAsync(customerId);
        if (customer is null)
        {
            throw new BankFaultException(
                BankFaultCodes.CustomerNotFound,
                $"Customer with ID '{customerId}' was not found.");
        }

        return new GetCustomerResponse
        {
            Customer = MapToContract(customer)
        };
    }

    public async Task<UpdateCustomerResponse> UpdateCustomerAsync(UpdateCustomerRequest request)
    {
        RequestValidator.EnsureNotNull(request, nameof(UpdateCustomerRequest));
        var customerId = RequestValidator.ValidateRequiredGuid(request.CustomerId, "CustomerId");

        EnsureCallerOwns(customerId);

        var firstName = RequestValidator.ValidateRequiredString(request.FirstName, "FirstName");
        var lastName = RequestValidator.ValidateRequiredString(request.LastName, "LastName");
        var email = RequestValidator.ValidateEmail(request.Email);
        var phone = RequestValidator.ValidateRequiredString(request.PhoneNumber, "PhoneNumber");

        var existing = await _customerRepository.GetByIdAsync(customerId);
        if (existing is null)
        {
            throw new BankFaultException(
                BankFaultCodes.CustomerNotFound,
                $"Customer with ID '{customerId}' was not found.");
        }

        var emailOwner = await _customerRepository.GetByEmailAsync(email);
        if (emailOwner is not null && emailOwner.CustomerId != customerId)
        {
            throw new BankFaultException(
                BankFaultCodes.DuplicateRequest,
                $"Another customer with email '{email}' already exists.");
        }

        existing.FirstName = firstName;
        existing.LastName = lastName;
        existing.Email = email;
        existing.PhoneNumber = phone;
        existing.UpdatedAt = DateTime.UtcNow;

        var updated = await _customerRepository.UpdateAsync(existing);
        if (updated is null)
        {
            throw new BankFaultException(
                BankFaultCodes.CustomerNotFound,
                $"Customer with ID '{customerId}' was not found.");
        }

        _logger.LogInformation("Updated customer {CustomerId}", updated.CustomerId);

        return new UpdateCustomerResponse
        {
            Customer = MapToContract(updated)
        };
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request)
    {
        RequestValidator.EnsureNotNull(request, nameof(LoginRequest));
        var email = RequestValidator.ValidateEmail(request.Email);
        var password = RequestValidator.ValidateLoginPassword(request.Password);

        var customer = await _customerRepository.GetByEmailAsync(email);
        var credential = customer is null
            ? null
            : await _credentialRepository.GetByCustomerIdAsync(customer.CustomerId);

        if (customer is null || credential is null)
        {
            // Verify against a static hash so unknown emails take a similar amount of time as a
            // wrong password and cannot be distinguished by response timing.
            _passwordHasher.VerifyHashedPassword(
                new CustomerCredentialDto(),
                DummyPasswordHash,
                password);
            throw InvalidCredentials();
        }

        var verification = _passwordHasher.VerifyHashedPassword(credential, credential.PasswordHash, password);
        if (verification == PasswordVerificationResult.Failed)
        {
            throw InvalidCredentials();
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            try
            {
                var newHash = _passwordHasher.HashPassword(credential, password);
                await _credentialRepository.UpdateHashAsync(credential.CustomerId, newHash, DateTime.UtcNow);
            }
            catch (Exception rehashError)
            {
                // A rehash is an optimization; never fail a valid login because it could not be persisted.
                _logger.LogWarning(
                    rehashError,
                    "Could not persist rehashed password for customer {CustomerId}",
                    customer.CustomerId);
            }
        }

        var token = _tokenService.CreateToken(customer);
        _logger.LogInformation("Login succeeded for customer {CustomerId}", customer.CustomerId);

        return new LoginResponse
        {
            Customer = MapToContract(customer),
            AccessToken = token.AccessToken,
            TokenType = token.TokenType,
            ExpiresAtUtc = token.ExpiresAtUtc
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

    private static BankFaultException InvalidCredentials() => new(
        BankFaultCodes.InvalidCredentials,
        "Email or password is incorrect.");

    private static CustomerContract MapToContract(CustomerDto dto) => new()
    {
        CustomerId = dto.CustomerId.ToString("D"),
        FirstName = dto.FirstName,
        LastName = dto.LastName,
        Email = dto.Email,
        PhoneNumber = dto.PhoneNumber,
        CreatedAt = dto.CreatedAt,
        UpdatedAt = dto.UpdatedAt
    };
}
