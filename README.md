# BankConnect – Banking Customer Service Integration (SOAP API Layer)

This repository contains the **SOAP 1.1 API Layer** (`BankConnect.Api`), the **Shared Contracts & Abstractions Layer** (`BankConnect.Abstractions`), the **EF Core Data Layer** (`BankConnect.Data`) targeting MariaDB through Pomelo, and the **xUnit Test Suite** (`BankConnect.Tests`) built on **.NET 8**, **ASP.NET Core**, and **SoapCore (`1.2.1.18`)** using `DataContractSerializer`.

---

## 1. Solution Structure

```text
BankConnect.sln
├── BankConnect.Abstractions/   # Shared DTOs & async interfaces for Data (EF Core) and Messaging (Azure Service Bus)
├── BankConnect.Data/           # EF Core 8 + Pomelo MariaDB repositories, DbContext, DI wiring, and migrations
├── BankConnect.Seeder/         # Optional console app that applies migrations and seeds demo customers, accounts, and transactions
├── BankConnect.Api/            # ASP.NET Core + SoapCore SOAP 1.1 endpoints, contracts, faults, validation, middleware, stubs
├── BankConnect.Tests/          # xUnit unit & integration tests (validation, idempotency, EF InMemory repositories, fault mapping, WSDL, transfer flow)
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

### Run the data-layer tests only
The repository tests under `BankConnect.Tests/Data` run the real `BankConnect.Data` repositories
against the EF Core InMemory provider — no MariaDB instance and no demo stubs. Each test gets a
uniquely named database so state never leaks between tests:

```bash
dotnet test BankConnect.sln --filter FullyQualifiedName~BankConnect.Tests.Data
```

Because InMemory does not enforce unique indexes or foreign keys, the `DbUpdateException`
unique-index race fallback in `TransactionRepository.CreatePendingAsync` is intentionally not
covered; the normal idempotency pre-check path is.

### Configure the data layer (MariaDB)
The API uses the EF Core data layer in `BankConnect.Data` by default. Supply a real MariaDB
connection string through `ConnectionStrings__DefaultConnection`, then apply the committed
migration before starting the API:

```bash
dotnet tool install --global dotnet-ef --version 8.0.33   # once per machine

ConnectionStrings__DefaultConnection="Server=localhost;Port=3306;Database=bankconnect;User=bankconnect;Password=..." \
  dotnet ef database update --project BankConnect.Data --startup-project BankConnect.Data

ConnectionStrings__DefaultConnection="Server=localhost;Port=3306;Database=bankconnect;User=bankconnect;Password=..." \
  dotnet run --project BankConnect.Api
```

If the connection string is missing or still contains the `PLACEHOLDER_` value, startup fails with
a clear `InvalidOperationException`.

### Seed demo data (optional)
`BankConnect.Seeder` is a small console app that references the Data layer, applies the committed
migrations, and inserts a few demo customers, accounts, and transactions. It reads the same
`ConnectionStrings__DefaultConnection` environment variable:

```bash
ConnectionStrings__DefaultConnection="Server=localhost;Port=3306;Database=bankconnect;User=bankconnect;Password=..." \
  dotnet run --project BankConnect.Seeder
```

The seeder is idempotent: it looks records up by email, IBAN, and idempotency key, so re-running it
skips rows that already exist. It refuses to run when the connection string is missing or still
contains `PLACEHOLDER_`.

### Start the SOAP API server without a database
For demos or local development without MariaDB, enable the in-memory repository stubs:

```bash
Data__UseInMemoryStubs=true dotnet run --project BankConnect.Api
```

The server listens on the fixed local address **`http://localhost:5080`** (configured in `BankConnect.Api/Properties/launchSettings.json`). The stubs seed demo customers, accounts, and one completed transaction; the MariaDB schema contains **no demo rows** unless you run `BankConnect.Seeder`.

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

## 4. Data and Messaging Layers

The SOAP API layer depends strictly on interfaces in `BankConnect.Abstractions`.

### Data Layer (EF Core + MariaDB) — implemented

The Data layer lives in **`BankConnect.Data`** and is registered with
`builder.Services.AddBankConnectData(builder.Configuration)`. It targets **MariaDB** through
**Pomelo.EntityFrameworkCore.MySql** and reuses the shared DTOs as EF models; all mapping is
Fluent-API configuration, so `BankConnect.Abstractions` stays free of EF Core and serialization
attributes.

- **Repositories**: `CustomerRepository`, `AccountRepository`, `TransactionRepository` implement
  `ICustomerRepository`, `IAccountRepository`, and `ITransactionRepository`.
- **Schema**: the committed initial migration is in `BankConnect.Data/Migrations`; apply it with
  `dotnet ef database update --project BankConnect.Data --startup-project BankConnect.Data`.
- **Connection string**: `ConnectionStrings:DefaultConnection` in `appsettings.json`, supplied at
  runtime through the `ConnectionStrings__DefaultConnection` environment variable. Startup fails
  fast if the value is missing or still contains `PLACEHOLDER_`.
- **Seed data**: the schema is empty by default. Create records through the SOAP API
  (`CreateCustomer`, then `OpenAccount`), run `BankConnect.Seeder` for demo rows, or run with
  `Data__UseInMemoryStubs=true` to use the demo stubs.
- **No money movement**: `CreatePendingAsync` persists `PENDING` transactions only; repositories
  never change account balances.
- **Test coverage**: the EF Core InMemory tests under `BankConnect.Tests/Data` verify create/read,
  case-insensitive email and IBAN lookups, customer-account ownership ordering, `PENDING` forcing,
  idempotent deduplication, history filtering/ordering, and balance immutability.

### Messaging Layer (Azure Service Bus) — still stubbed

Implement `ITransferRequestPublisher` (`BankConnect.Abstractions/Interfaces/ITransferRequestPublisher.cs`)
using the placeholders under `ServiceBus:ConnectionString` and `ServiceBus:TransferQueueName` in
`appsettings.json`:
- `Task PublishAsync(TransferRequestMessage msg, CancellationToken ct = default)`
- `TransferRequestMessage` carries: `TransactionId`, `IdempotencyKey`, `FromIban`, `ToIban`, `Amount`, `Currency`, `Description`, `CorrelationId`, `CreatedAt`.

Until then, `Program.cs` registers `AddLoggingTransferPublisherStub()` alongside the real data layer.
Replace that call with the Messaging team's registration when it is ready.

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

// Data layer: in-memory stubs for tests/dev, EF Core + MariaDB otherwise; Messaging is still stubbed.
if (builder.Configuration.GetValue<bool>("Data:UseInMemoryStubs"))
{
    builder.Services.AddInMemoryStubs();
}
else
{
    builder.Services.AddBankConnectData(builder.Configuration);
    builder.Services.AddLoggingTransferPublisherStub();
}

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

