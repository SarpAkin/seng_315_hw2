using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using BankConnect.Api.Contracts;
using BankConnect.Api.Faults;
using BankConnect.Api.Validation;

namespace BankConnect.Api.Services;

/// <summary>
/// SOAP service implementation for customer management operations.
/// </summary>
public class CustomerService : ICustomerService
{
    private readonly ICustomerRepository _customerRepository;
    private readonly ILogger<CustomerService> _logger;

    public CustomerService(ICustomerRepository customerRepository, ILogger<CustomerService> logger)
    {
        _customerRepository = customerRepository;
        _logger = logger;
    }

    public async Task<CreateCustomerResponse> CreateCustomerAsync(CreateCustomerRequest request)
    {
        RequestValidator.EnsureNotNull(request, nameof(CreateCustomerRequest));
        var firstName = RequestValidator.ValidateRequiredString(request.FirstName, "FirstName");
        var lastName = RequestValidator.ValidateRequiredString(request.LastName, "LastName");
        var email = RequestValidator.ValidateEmail(request.Email);
        var phone = RequestValidator.ValidateRequiredString(request.PhoneNumber, "PhoneNumber");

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

        var created = await _customerRepository.CreateAsync(dto);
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

    /// <summary>
    /// Demonstration-only stub login: looks a customer up by email and accepts any non-empty password.
    /// Credentials are neither verified nor stored, and no token or session is issued.
    /// </summary>
    public async Task<LoginResponse> LoginAsync(LoginRequest request)
    {
        RequestValidator.EnsureNotNull(request, nameof(LoginRequest));
        var email = RequestValidator.ValidateEmail(request.Email);
        RequestValidator.ValidateRequiredString(request.Password, "Password");

        var customer = await _customerRepository.GetByEmailAsync(email);
        if (customer is null)
        {
            throw new BankFaultException(
                BankFaultCodes.CustomerNotFound,
                $"Customer with email '{email}' was not found.");
        }

        _logger.LogInformation("Login succeeded for customer {CustomerId}", customer.CustomerId);

        return new LoginResponse
        {
            Customer = MapToContract(customer)
        };
    }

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

