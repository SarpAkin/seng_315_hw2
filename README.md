# BankConnect – Banking Customer Service Integration (SOAP API Layer)

This repository contains the **SOAP 1.1 API Layer** (`BankConnect.Api`), the **Shared Contracts & Abstractions Layer** (`BankConnect.Abstractions`), and the **xUnit Test Suite** (`BankConnect.Tests`) built on **.NET 8**, **ASP.NET Core**, and **SoapCore (`1.2.1.18`)** using `DataContractSerializer`.

---

## 1. Solution Structure

```text
BankConnect.sln
├── BankConnect.Abstractions/   # Shared DTOs & async interfaces for Data (EF Core) and Messaging (Azure Service Bus)
├── BankConnect.Api/            # ASP.NET Core + SoapCore SOAP 1.1 endpoints, contracts, faults, validation, middleware, stubs
├── BankConnect.Tests/          # xUnit unit & integration tests (validation, idempotency, fault mapping, WSDL, transfer flow)
└── docs/                       # Sample SOAP 1.1 request/response XMLs, fault examples, and SoapUI import guide
```

---

## 2. How to Build, Run, and Test

### Build the solution
```bash
dotnet build BankConnect.sln
```

### Run all xUnit tests
```bash
dotnet test BankConnect.sln
```

### Start the SOAP API server
```bash
dotnet run --project BankConnect.Api
```
The server listens on the fixed local address **`http://localhost:5080`** (configured in `BankConnect.Api/Properties/launchSettings.json`).

---

## 3. WSDL URLs & Operations

| Service | Endpoint | WSDL URL | XML Namespace | Operations |
| --- | --- | --- | --- | --- |
| **CustomerService** | `/CustomerService.svc` | `http://localhost:5080/CustomerService.svc?wsdl` | `http://bankconnect.example/customer` | `CreateCustomer`, `GetCustomer`, `UpdateCustomer` |
| **AccountService** | `/AccountService.svc` | `http://localhost:5080/AccountService.svc?wsdl` | `http://bankconnect.example/account` | `OpenAccount`, `GetBalance`, `GetAccountsByCustomer` |
| **TransferService** | `/TransferService.svc` | `http://localhost:5080/TransferService.svc?wsdl` | `http://bankconnect.example/transfer` | `TransferMoney`, `GetTransferStatus`, `GetTransactionHistory` |

### Fault Contract (`http://bankconnect.example/faults`)
All operations declare `[FaultContract(typeof(BankFault))]`. Business and unexpected errors return a SOAP 1.1 `<s:Fault>` containing `<detail><BankFault>` with:
- `Code`: `INVALID_AMOUNT`, `ACCOUNT_NOT_FOUND`, `CUSTOMER_NOT_FOUND`, `DUPLICATE_REQUEST`, `VALIDATION_ERROR`, or `INTERNAL_ERROR`
- `Message`: Human-readable error summary (stack traces are never leaked)
- `CorrelationId`: Per-request correlation ID (`X-Correlation-ID`)

---

## 4. What Teammates Must Implement (`BankConnect.Abstractions`)

The SOAP API layer depends strictly on interfaces in `BankConnect.Abstractions`. Currently, temporary in-memory stubs are registered via `builder.Services.AddInMemoryStubs()` in `Program.cs`.

### Data Layer Team (Entity Framework Core)
Implement the following interfaces against SQL Server / PostgreSQL using the connection string placeholder `ConnectionStrings:DefaultConnection` in `appsettings.json`:
1. **`ICustomerRepository`** (`BankConnect.Abstractions/Interfaces/ICustomerRepository.cs`):
   - `Task<CustomerDto> CreateAsync(CustomerDto customer, CancellationToken ct = default)`
   - `Task<CustomerDto?> GetByIdAsync(Guid customerId, CancellationToken ct = default)`
   - `Task<CustomerDto?> GetByEmailAsync(string email, CancellationToken ct = default)`
   - `Task<CustomerDto?> UpdateAsync(CustomerDto customer, CancellationToken ct = default)`
2. **`IAccountRepository`** (`BankConnect.Abstractions/Interfaces/IAccountRepository.cs`):
   - `Task<AccountDto> CreateAsync(AccountDto account, CancellationToken ct = default)`
   - `Task<AccountDto?> GetByIbanAsync(string iban, CancellationToken ct = default)`
   - `Task<IReadOnlyList<AccountDto>> GetByCustomerIdAsync(Guid customerId, CancellationToken ct = default)`
3. **`ITransactionRepository`** (`BankConnect.Abstractions/Interfaces/ITransactionRepository.cs`):
   - `Task<TransactionDto?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken ct = default)`
   - `Task<TransactionDto> CreatePendingAsync(TransactionDto transaction, CancellationToken ct = default)`
   - `Task<TransactionDto?> GetByIdAsync(Guid transactionId, CancellationToken ct = default)`
   - `Task<IReadOnlyList<TransactionDto>> GetHistoryAsync(TransactionHistoryFilterDto filter, CancellationToken ct = default)`

### Messaging Layer Team (Azure Service Bus)
Implement the following interface using the placeholders under `ServiceBus:ConnectionString` and `ServiceBus:TransferQueueName` in `appsettings.json`:
1. **`ITransferRequestPublisher`** (`BankConnect.Abstractions/Interfaces/ITransferRequestPublisher.cs`):
   - `Task PublishAsync(TransferRequestMessage msg, CancellationToken ct = default)`
   - `TransferRequestMessage` carries: `TransactionId`, `IdempotencyKey`, `FromIban`, `ToIban`, `Amount`, `Currency`, `Description`, `CorrelationId`, `CreatedAt`.

To swap the temporary stubs for the real implementations, replace `builder.Services.AddInMemoryStubs();` in `BankConnect.Api/Program.cs` with the Data and Messaging DI registration extension methods.

---

## 5. Live Presentation Walkthrough Snippets

### Snippet A: Initializing the SOAP API Layer (`BankConnect.Api/Program.cs`)
```csharp
// Register SoapCore and custom FaultExceptionTransformer so domain and unexpected errors return SOAP 1.1 BankFaults
builder.Services.AddSoapCore();
builder.Services.AddSingleton<IFaultExceptionTransformer, BankFaultExceptionTransformer>();

// Register SOAP Service implementations
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<ITransferService, TransferService>();

// Register temporary in-memory stubs for Data (EF Core) and Messaging (Azure Service Bus) layers
builder.Services.AddInMemoryStubs();

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseRouting();
app.UseCors("SoapCorsPolicy");

// Map SOAP 1.1 endpoints with DataContractSerializer and ?wsdl generation
var appBuilder = (IApplicationBuilder)app;
appBuilder.UseSoapEndpoint<ICustomerService>("/CustomerService.svc", new SoapEncoderOptions(), SoapSerializer.DataContractSerializer);
appBuilder.UseSoapEndpoint<IAccountService>("/AccountService.svc", new SoapEncoderOptions(), SoapSerializer.DataContractSerializer);
appBuilder.UseSoapEndpoint<ITransferService>("/TransferService.svc", new SoapEncoderOptions(), SoapSerializer.DataContractSerializer);
```

### Snippet B: Implementing an Asynchronous, Idempotent Operation (`TransferService.TransferMoneyAsync`)
```csharp
public async Task<TransferMoneyResponse> TransferMoneyAsync(TransferMoneyRequest request)
{
    // 1. Validate request inputs (throws BankFaultException on invalid IBAN, amount <= 0, unsupported currency, etc.)
    RequestValidator.EnsureNotNull(request, nameof(TransferMoneyRequest));
    var idempotencyGuid = RequestValidator.ValidateRequiredGuid(request.IdempotencyKey, "IdempotencyKey");
    var normalizedIdempotencyKey = idempotencyGuid.ToString("D");

    var fromIban = RequestValidator.ValidateIban(request.FromIban, "FromIban");
    var toIban = RequestValidator.ValidateIban(request.ToIban, "ToIban");
    RequestValidator.ValidateDistinctIbans(fromIban, toIban);
    RequestValidator.ValidatePositiveAmount(request.Amount);
    var currency = RequestValidator.ValidateCurrency(request.Currency);

    // 2. Idempotency check: return existing TransactionId if the same IdempotencyKey is sent twice
    var existingTransaction = await _transactionRepository.GetByIdempotencyKeyAsync(normalizedIdempotencyKey);
    if (existingTransaction is not null)
    {
        return new TransferMoneyResponse
        {
            TransactionId = existingTransaction.TransactionId.ToString("D"),
            Status = existingTransaction.Status,
            CreatedAt = existingTransaction.CreatedAt
        };
    }

    // 3. Verify source and destination accounts exist, persist a PENDING transaction (no balance movement here),
    //    and publish TransferRequestMessage to Azure Service Bus via ITransferRequestPublisher
    var savedTransaction = await _transactionRepository.CreatePendingAsync(pendingTransaction);
    await _publisher.PublishAsync(message);

    return new TransferMoneyResponse
    {
        TransactionId = savedTransaction.TransactionId.ToString("D"),
        Status = savedTransaction.Status, // "PENDING"
        CreatedAt = savedTransaction.CreatedAt
    };
}
```

