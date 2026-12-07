# BankConnect Architecture & Class Reference Guide

This document provides a detailed breakdown of every class and interface across the **BankConnect** solution (`BankConnect.Abstractions`, `BankConnect.Data`, `BankConnect.Api`, and `BankConnect.Tests`). Use this guide both for team onboarding and for explaining the architecture during your live project presentation.

---

## 1. High-Level Request Lifecycle

```text
[SOAP Client / Browser UI / SoapUI]
        │
        │  HTTP POST /TransferService.svc (SOAP 1.1 XML Envelope)
        ▼
┌─────────────────────────────────────────────────────────────────────────┐
│ BankConnect.Api (ASP.NET Core + SoapCore Pipeline)                      │
│                                                                         │
│  1. Global Fallback Exception Middleware (Program.cs)                   │
│  2. CorrelationIdMiddleware (reads/creates X-Correlation-ID + LogScope) │
│  3. CORS Middleware (validates Origin + SOAPAction preflight)           │
│  4. SoapCore Endpoint Middleware (deserializes XML -> Request Contract) │
│  5. Service Class (CustomerService / AccountService / TransferService)  │
│       ├─► RequestValidator (validates IBAN, GUID, Amount, Currency...)  │
│       ├─► Repository / Publisher Interfaces (BankConnect.Abstractions)  │
│       └─► Throws BankFaultException on domain/validation error          │
│  6. BankFaultExceptionTransformer (converts exceptions -> SOAP Fault)   │
└─────────────────────────────────────────────────────────────────────────┘
        │                                           │
        ▼                                           ▼
┌──────────────────────────────┐     ┌────────────────────────────────────┐
│ Data Layer                   │     │ Messaging Layer (Teammate / Stub)  │
│  - BankConnect.Data (EF Core)│     │  - ITransferRequestPublisher       │
│  - ICustomerRepository       │     │    (Azure Service Bus Queue/Topic) │
│  - IAccountRepository        │     └────────────────────────────────────┘
│  - ITransactionRepository    │
│  (In-memory stubs in tests)  │
└──────────────────────────────┘
```

---

## 2. `BankConnect.Abstractions` Project
**Purpose**: The shared contract boundary between your SOAP API layer and the Data Layer (**EF Core + MariaDB**, implemented in `BankConnect.Data`) and Messaging Layer (**Azure Service Bus**). It has **zero external dependencies** so any project can reference it cleanly.

### 2.1 Interfaces (`BankConnect.Abstractions/Interfaces/`)

| Interface | File | Job & Purpose | Who Implements It |
| --- | --- | --- | --- |
| **`ICustomerRepository`** | `Interfaces/ICustomerRepository.cs` | Defines async CRUD operations for customers (`CreateAsync`, `GetByIdAsync`, `GetByEmailAsync`, `UpdateAsync`). Returns plain `CustomerDto` objects rather than EF Core entities so database internals never leak into the SOAP API layer. | `BankConnect.Data` (EF Core) / Stubbed by `InMemoryCustomerRepository` for tests/dev |
| **`IAccountRepository`** | `Interfaces/IAccountRepository.cs` | Defines async operations for bank accounts (`CreateAsync`, `GetByIbanAsync`, `GetByCustomerIdAsync`). Used by `AccountService` to open accounts and query balances, and by `TransferService` to verify that `FromIban` and `ToIban` exist before accepting a transfer. | `BankConnect.Data` (EF Core) / Stubbed by `InMemoryAccountRepository` for tests/dev |
| **`ITransactionRepository`** | `Interfaces/ITransactionRepository.cs` | Defines async operations for transfer transactions: `GetByIdempotencyKeyAsync` (for deduplicating retried requests), `CreatePendingAsync` (persists a new `PENDING` transfer without moving money), `GetByIdAsync` (for `GetTransferStatus`), `GetHistoryAsync` (for filtered transaction history), and `SettlePendingAsync` (the only method allowed to move balances: atomically settles a `PENDING` transfer, is idempotent for already-settled transactions, and returns `null` for unknown transactions). | `BankConnect.Data` (EF Core) / Stubbed by `InMemoryTransactionRepository` for tests/dev |
| **`ITransferRequestPublisher`** | `Interfaces/ITransferRequestPublisher.cs` | Defines a single method `PublishAsync(TransferRequestMessage msg, CancellationToken ct)` that sends an accepted transfer command to Azure Service Bus so the background worker can move funds asynchronously. | `ServiceBusTransferQueue` (Azure Service Bus) / Stubbed by `LoggingTransferRequestPublisher` |

### 2.2 Shared DTOs (`BankConnect.Abstractions/Models/`)

| Class | File | Job & Purpose |
| --- | --- | --- |
| **`CustomerDto`** | `Models/CustomerDto.cs` | Plain data container representing a customer (`CustomerId`, `FirstName`, `LastName`, `Email`, `PhoneNumber`, `CreatedAt`, `UpdatedAt`). |
| **`AccountDto`** | `Models/AccountDto.cs` | Plain data container representing a bank account (`AccountId`, `CustomerId`, `Iban`, `Currency`, `Balance`, `Status`, `CreatedAt`, `UpdatedAt`). |
| **`TransactionDto`** | `Models/TransactionDto.cs` | Plain data container representing a money transfer record (`TransactionId`, `IdempotencyKey`, `FromIban`, `ToIban`, `Amount`, `Currency`, `Description`, `Status`, `FailureReason`, `CreatedAt`, `UpdatedAt`). |
| **`TransactionHistoryFilterDto`** | `Models/TransactionHistoryFilterDto.cs` | Encapsulates search criteria for `ITransactionRepository.GetHistoryAsync`: `CustomerId`, `Iban`, optional `FromDate`, optional `ToDate`, and optional `Status`. |
| **`TransferRequestMessage`** | `Models/TransferRequestMessage.cs` | The message contract sent over Azure Service Bus when `TransferMoney` creates a `PENDING` transaction. Includes `CorrelationId` so the background consumer logs can be correlated with the initial SOAP request. |

---

## 3. `BankConnect.Api` Project
**Purpose**: Hosts the ASP.NET Core web application, configures CORS and middleware, defines the WCF/SoapCore `[ServiceContract]` and `[DataContract]` schemas, validates inputs, maps exceptions to SOAP 1.1 Faults, and provides temporary in-memory stubs.

### 3.1 Application Entry Point (`Program.cs`)
- **`Program`** (`BankConnect.Api/Program.cs`):
  - **Job**: Configures Dependency Injection (DI) and the HTTP middleware pipeline.
  - **Key Responsibilities**:
    1. Reads `Cors:AllowedOrigins` from `appsettings.json` and registers `"SoapCorsPolicy"` allowing `POST`, `GET`, `OPTIONS` and headers `Content-Type`, `SOAPAction`, and `X-Correlation-ID`.
    2. Registers SoapCore (`AddSoapCore()`) and registers `BankFaultExceptionTransformer` as `IFaultExceptionTransformer`.
    3. Registers `ICustomerService`, `IAccountService`, and `ITransferService` with Scoped lifetime.
    4. Reads `Data:UseInMemoryStubs` and `Messaging:UseInMemoryStubs` (the latter defaults to the former). It registers `AddInMemoryStubs()` or `AddBankConnectData(...)` for data, then `AddLoggingTransferPublisherStub()` or `AddServiceBusTransferMessaging(...)` for messaging. `Data:UseInMemoryStubs=true` with `Messaging:UseInMemoryStubs=false` throws because the consumer cannot settle against data stubs.
    5. Adds a global fallback middleware around the pipeline so any unexpected non-SOAP pipeline crash still returns a clean SOAP 1.1 `<s:Fault>` (`INTERNAL_ERROR`) built via `SoapEnvelopeBuilder.BuildFaultEnvelope(...)`.
    6. Registers `CorrelationIdMiddleware`, short-circuits browser `OPTIONS` preflight requests with `204 No Content`, and mounts `/CustomerService.svc`, `/AccountService.svc`, and `/TransferService.svc` using `SoapSerializer.DataContractSerializer`.

---

### 3.2 Shared SOAP Classes & Contracts (`BankConnect.Api/Contracts/`)

| Class / Interface | File | Job & Purpose |
| --- | --- | --- |
| **`SoapConstants`** | `Contracts/SoapConstants.cs` | **Centralized SOAP Constants**: Eliminates hardcoded string repetition across the project. Holds `Soap11EnvelopeNamespace`, service XML namespaces (`Namespaces.Customer`, `Account`, `Transfer`, `Faults`), endpoint routes (`Endpoints.CustomerService`, etc.), service names (`ServiceNames`), and helper methods (`Actions.ForCustomer(...)`, `ForAccount(...)`, `ForTransfer(...)`) that construct standard `SOAPAction` header URIs. |
| **`SoapEnvelopeBuilder`** | `Contracts/SoapEnvelopeBuilder.cs` | **Reusable SOAP 1.1 Envelope Builder**: Programmatically builds valid SOAP 1.1 `<soapenv:Envelope>`, `<soapenv:Header>`, `<soapenv:Body>`, and `<s:Fault>` XML documents using `XDocument` and `DataContractSerializer`. Prevents repetitive raw XML string templates when generating fault responses or sending SOAP requests in integration tests. |
| **`SoapHeaderData`** | `Contracts/SoapEnvelopeBuilder.cs` | Represents optional SOAP `<Header>` metadata (such as `CorrelationId`) that can be serialized into the `<soapenv:Header>` block by `SoapEnvelopeBuilder`. |
| **`ICustomerService`** & Customer Contracts | `Contracts/CustomerContracts.cs` | Defines the `[ServiceContract]` for `CustomerService` (`http://bankconnect.example/customer`) and explicit request/response `[DataContract]` classes: `LoginRequest`, `LoginResponse` (customer + `AccessToken`/`TokenType`/`ExpiresAtUtc`), `CreateCustomerRequest` (includes `Password`), `CreateCustomerResponse`, `GetCustomerRequest`, `GetCustomerResponse`, `UpdateCustomerRequest`, `UpdateCustomerResponse`, and `CustomerContract`. Every `[DataMember]` has explicit `Name`, `Order`, and `IsRequired` attributes so the generated WSDL is deterministic. `CreateCustomerAsync`/`LoginAsync` are `[AllowAnonymous]`; `GetCustomerAsync`/`UpdateCustomerAsync` are `[Authorize]`. |
| **`IAccountService`** & Account Contracts | `Contracts/AccountContracts.cs` | Defines the `[ServiceContract]` for `AccountService` (`http://bankconnect.example/account`), its request/response `[DataContract]` classes, and `[Authorize]` on every operation. Ownership is enforced in the service by comparing the token `sub` with the requested `CustomerId` or the account's `CustomerId`. |
| **`ITransferService`** & Transfer Contracts | `Contracts/TransferContracts.cs` | Defines the `[ServiceContract]` for `TransferService` (`http://bankconnect.example/transfer`), its request/response `[DataContract]` classes, and `[Authorize]` on every operation. Ownership is enforced in the service against the source/destination accounts and transaction participant IBANs. |

---

### 3.3 Faults & Error Handling (`BankConnect.Api/Faults/`)

| Class | File | Job & Purpose |
| --- | --- | --- |
| **`BankFault`** | `Faults/BankFault.cs` | The `[DataContract]` serialized inside the `<detail>` element of a SOAP 1.1 Fault (`http://bankconnect.example/faults`). Contains `Code` (machine-readable error code), `Message` (human-readable explanation), and `CorrelationId` (request trace ID). Attached to every operation via `[FaultContract(typeof(BankFault))]` so SoapUI imports the fault schema from the WSDL. |
| **`BankFaultCodes`** | `Faults/BankFaultCodes.cs` | Static constants for all allowed fault codes: `INVALID_AMOUNT`, `ACCOUNT_NOT_FOUND`, `CUSTOMER_NOT_FOUND`, `DUPLICATE_REQUEST`, `VALIDATION_ERROR`, `INVALID_CREDENTIALS`, `UNAUTHENTICATED`, `FORBIDDEN`, `TRANSACTION_NOT_FOUND`, and `INTERNAL_ERROR`. |
| **`BankFaultExceptionTransformer`** | `Faults/BankFaultExceptionTransformer.cs` | Maps `BankFaultException` and typed faults to the SOAP `<detail><BankFault>` payload, maps `AuthenticationException` to `UNAUTHENTICATED`, maps `UnauthorizedAccessException` to `FORBIDDEN`, and turns everything else into a generic `INTERNAL_ERROR` without leaking messages or stack traces. |
| **`BankFaultException`** | `Faults/BankFaultException.cs` | Custom domain/validation exception thrown by `RequestValidator` and the SOAP service classes whenever a business rule or input check fails. Carries the `Code` and `Message`. |
| **`BankFaultExceptionTransformer`** | `Faults/BankFaultExceptionTransformer.cs` | Implements SoapCore's `IFaultExceptionTransformer`. Intercepts any exception thrown during a SOAP operation:<br>1. Unwraps `TargetInvocationException` if present.<br>2. If the exception is a `BankFaultException`, logs a warning and populates a `BankFault` with its `Code`, `Message`, and current `CorrelationId`.<br>3. If the exception is any unexpected runtime error (e.g., database timeout or null reference), logs the full error privately and returns a generic `BankFault` with `Code = INTERNAL_ERROR` and `"An unexpected internal error occurred."` so stack traces and internal class names are **never leaked** to clients.<br>4. Wraps the `BankFault` in `FaultException<BankFault>` and delegates XML serialization to SoapCore's `DefaultFaultExceptionTransformer<CustomMessage>`. |

---

### 3.4 Validation (`BankConnect.Api/Validation/`)

| Class | File | Job & Purpose |
| --- | --- | --- |
| **`RequestValidator`** | `Validation/RequestValidator.cs` | Centralized static input validator used by all three SOAP services before calling repositories. Validates:<br>• **`EnsureNotNull`**: Ensures the request body is not null (`VALIDATION_ERROR`).<br>• **`ValidateRequiredString`**: Rejects null/empty strings (`VALIDATION_ERROR`).<br>• **`ValidateRequiredGuid`**: Ensures `CustomerId`, `TransactionId`, and `IdempotencyKey` are valid non-empty GUIDs (`VALIDATION_ERROR`).<br>• **`ValidateEmail`**: Validates email syntax with a compiled regex (`VALIDATION_ERROR`).<br>• **`ValidateIban`**: Strips spaces, uppercases, checks length (15–34 chars) and ISO IBAN structure (`^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}$`) (`VALIDATION_ERROR`).<br>• **`ValidateCurrency`**: Restricts currency to `TRY`, `USD`, or `EUR` (`VALIDATION_ERROR`).<br>• **`ValidatePositiveAmount`**: Rejects `Amount <= 0` with **`INVALID_AMOUNT`**.<br>• **`ValidateInitialDeposit`**: Rejects negative initial deposits with **`INVALID_AMOUNT`**.<br>• **`ValidateDistinctIbans`**: Rejects transfers where `FromIban == ToIban` (`VALIDATION_ERROR`).<br>• **`ValidateOptionalStatus`**: Validates optional transaction status filters (`PENDING`, `COMPLETED`, `FAILED`).<br>• **`ValidateNewPassword`**: Rejects empty/under-8/over-128 passwords (`VALIDATION_ERROR`) and never trims them.<br>• **`ValidateLoginPassword`**: Rejects empty/over-128 passwords but allows any length ≥ 1 so existing credentials keep working. |

---

### 3.5 Middleware (`BankConnect.Api/Middleware/`)

| Class | File | Job & Purpose |
| --- | --- | --- |
| **`CorrelationIdMiddleware`** | `Middleware/CorrelationIdMiddleware.cs` | Per-request ASP.NET Core middleware that:<br>1. Reads `X-Correlation-ID` from the incoming HTTP request header, or generates a new GUID if absent.<br>2. Stores the correlation ID in `HttpContext.Items` and an `AsyncLocal<string?>` (`CurrentCorrelationId`) so services and `BankFaultExceptionTransformer` can access it without coupling to `HttpContext`.<br>3. Echoes `X-Correlation-ID` back in the HTTP response headers.<br>4. Opens an `ILogger.BeginScope` with `CorrelationId` so all log entries for that SOAP call carry the same trace ID. |

---

### 3.6 SOAP Service Implementations (`BankConnect.Api/Services/`)

| Class | File | Job & Purpose |
| --- | --- | --- |
| **`CustomerService`** | `Services/CustomerService.cs` | Implements `ICustomerService` (`/CustomerService.svc`):<br>• **`LoginAsync`**: Validates email and password, looks up the customer and their `CustomerCredentials` record, and verifies with `PasswordHasher.VerifyHashedPassword`. Unknown email and wrong password both return `INVALID_CREDENTIALS`; a dummy verification keeps the timing similar. On `SuccessRehashNeeded` it best-effort persists the new hash. On success it issues an HS256 JWT via `IJwtTokenService` and returns the customer plus `AccessToken`/`TokenType`/`ExpiresAtUtc`.<br>• **`CreateCustomerAsync`**: Validates profile fields and the new password (8–128 chars, not trimmed), checks `GetByEmailAsync` for duplicates (`DUPLICATE_REQUEST`), hashes the password, and persists customer + credential atomically with `CreateWithCredentialsAsync`.<br>• **`GetCustomerAsync`/`UpdateCustomerAsync`**: Require the token subject to equal the requested `CustomerId` (`FORBIDDEN`), then load/validate/update the record (`CUSTOMER_NOT_FOUND`, `DUPLICATE_REQUEST` for email collisions). |
| **`AccountService`** | `Services/AccountService.cs` | Implements `IAccountService` (`/AccountService.svc`):<br>• **`OpenAccountAsync`**: Validates `CustomerId`, `Currency` (`TRY`/`USD`/`EUR`), and `InitialDeposit >= 0`; requires the token subject to own `CustomerId` (`FORBIDDEN`); verifies the customer exists (`CUSTOMER_NOT_FOUND`); generates a 26-character Turkish IBAN; persists and returns the new `ACTIVE` account.<br>• **`GetBalanceAsync`**: Validates IBAN format, returns the account's balance/currency/status/timestamp (`ACCOUNT_NOT_FOUND`), and requires the account to belong to the token subject (`FORBIDDEN`).<br>• **`GetAccountsByCustomerAsync`**: Requires the token subject to own `CustomerId` (`FORBIDDEN`), verifies the customer exists, and returns that customer's accounts. |
| **`TransferService`** | `Services/TransferService.cs` | Implements `ITransferService` (`/TransferService.svc`):<br>• **`TransferMoneyAsync`**:<br>  1. Validates `IdempotencyKey` (non-empty GUID), `FromIban`, `ToIban` (`FromIban != ToIban`), `Amount > 0`, and `Currency`.<br>  2. **Idempotency check**: If the key already exists, only returns the existing `TransactionId` when the caller owns its source account; otherwise returns `DUPLICATE_REQUEST` without leaking the ID.<br>  3. Verifies both accounts exist (`ACCOUNT_NOT_FOUND`) and the caller owns the source account (`FORBIDDEN`); the destination may belong to anyone.<br>  4. Calls `ITransactionRepository.CreatePendingAsync` to store a `PENDING` transaction (**does not modify account balances**).<br>  5. Publishes a `TransferRequestMessage` (including `CorrelationId`) and returns `TransactionId` + `Status = "PENDING"`.<br>• **`GetTransferStatusAsync`**: Returns the transaction status/failure reason; unknown ID → `TRANSACTION_NOT_FOUND`; the caller must own the source or destination account (`FORBIDDEN`).<br>• **`GetTransactionHistoryAsync`**: Requires `CustomerId` to equal the token subject and any `Iban` to belong to the subject (`FORBIDDEN`), validates the date range/status, and returns matching transactions. |

---

### 3.7 In-Memory Stubs (test/dev only) (`BankConnect.Api/Stubs/`)

| Class | File | Job & Purpose |
| --- | --- | --- |
| **`InMemoryCustomerRepository`** | `Stubs/InMemoryCustomerRepository.cs` | Thread-safe (`ConcurrentDictionary`) in-memory implementation of `ICustomerRepository`. Pre-seeds two demo customers (`DemoCustomer1Id = 11111111-1111-1111-1111-111111111111` Ayse Yilmaz and `DemoCustomer2Id = 22222222-2222-2222-2222-222222222222` Mehmet Kaya). `CreateWithCredentialsAsync` writes the customer and delegates the credential write to `ICustomerCredentialRepository`, removing the customer again if that write fails. |
| **`InMemoryCustomerCredentialRepository`** | `Stubs/InMemoryCustomerCredentialRepository.cs` | Thread-safe in-memory implementation of `ICustomerCredentialRepository`. Seeds the two demo customers with a hash of `DemoCredentials.DemoPassword` (`Demo1234!`) via `IPasswordHasher<CustomerCredentialDto>` so stub-mode login matches the real data layer. |
| **`InMemoryAccountRepository`** | `Stubs/InMemoryAccountRepository.cs` | Thread-safe in-memory implementation of `IAccountRepository`. Pre-seeds three demo accounts (`TR330006100519786457841326` with `25000 TRY`, `TR330006100519786457841327` with `1500 USD`, and `TR330006100519786457841328` with `12000 TRY`). |
| **`InMemoryTransactionRepository`** | `Stubs/InMemoryTransactionRepository.cs` | Thread-safe in-memory implementation of `ITransactionRepository`. Enforces idempotency by indexing transactions by both `TransactionId` and `IdempotencyKey`, and pre-seeds one `COMPLETED` demo transaction (`cccccccc-1111-1111-1111-111111111111`). `SettlePendingAsync` throws `NotSupportedException`; the consumer is never registered in stub mode. |
| **`LoggingTransferRequestPublisher`** | `Stubs/LoggingTransferRequestPublisher.cs` | Fake implementation of `ITransferRequestPublisher` that logs every published `TransferRequestMessage` via `ILogger` and stores them in an in-memory queue (`PublishedMessages`) so unit tests can assert that messages were published accurately. |
| **`StubServiceCollectionExtensions`** | `Stubs/StubServiceCollectionExtensions.cs` | Provides `AddInMemoryStubs(this IServiceCollection services)` (the credential, customer, account, and transaction repository stubs, enabled by `Data:UseInMemoryStubs=true`) and `AddLoggingTransferPublisherStub(this IServiceCollection services)` (publisher only, used when `Messaging:UseInMemoryStubs=true`). |

---

### 3.8 Authentication (`BankConnect.Api/Auth/`)

| Class | File | Job & Purpose |
| --- | --- | --- |
| **`JwtOptions`** | `Auth/JwtOptions.cs` | Bound from `Auth:Jwt` (`Issuer`, `Audience`, `SigningKey`, `AccessTokenMinutes`, default 480). |
| **`IJwtTokenService` / `JwtTokenService`** | `Auth/IJwtTokenService.cs`, `Auth/JwtTokenService.cs` | Issues HS256 tokens with `sub = customerId`, `email`, `jti`, `iat`, `nbf`, `exp`, `iss`, and `aud`, returning `AccessToken`, `TokenType = "Bearer"`, and `ExpiresAtUtc`. |
| **`ICurrentCustomerAccessor` / `CurrentCustomerAccessor`** | `Auth/CurrentCustomerAccessor.cs` | Reads the `sub` claim from `HttpContext.User` and returns the customer GUID; throws the `UNAUTHENTICATED` `BankFaultException` when absent/invalid. Used by every ownership check. |
| **`AuthServiceCollectionExtensions`** | `Auth/AuthServiceCollectionExtensions.cs` | `AddBankConnectJwtAuth(...)` validates the signing key (≥32 UTF-8 bytes; fail-fast outside Development, ephemeral key with a warning in Development), registers JWT bearer validation with `MapInboundClaims = false` and 30s clock skew, `IHttpContextAccessor`, `IJwtTokenService`, `ICurrentCustomerAccessor`, and `IPasswordHasher<CustomerCredentialDto>`. |

---

### 3.9 Messaging (`BankConnect.Api/Messaging/`)

| Class | File | Job & Purpose |
| --- | --- | --- |
| **`ServiceBusOptions`** | `Messaging/ServiceBusOptions.cs` | Strongly typed `ServiceBus` configuration: `ConnectionString` and `TransferQueueName`, plus the `PLACEHOLDER_` prefix constant. |
| **`MessagingServiceCollectionExtensions`** | `Messaging/MessagingServiceCollectionExtensions.cs` | `AddServiceBusTransferMessaging(IConfiguration)` binds and validates `ServiceBusOptions` with `ValidateOnStart()`, registers a shared `ServiceBusClient` and `ServiceBusSender`, maps `ITransferRequestPublisher` to `ServiceBusTransferQueue`, and registers `TransferConsumer` as a hosted service. |
| **`ServiceBusTransferQueue`** | `Messaging/ServiceBusTransferQueue.cs` | Producer implementation of `ITransferRequestPublisher`. Publishes the JSON `TransferRequestMessage` with `MessageId = TransactionId`, `CorrelationId`, and `ContentType = application/json` through the DI-owned `ServiceBusSender`. |
| **`TransferConsumer`** | `Messaging/TransferConsumer.cs` | Hosted `BackgroundService` consuming the transfer queue with `AutoCompleteMessages = false`. Deserializes each message, resolves a scoped `ITransactionRepository`, and calls `SettlePendingAsync`. Completes `COMPLETED`/`FAILED` settlements, dead-letters invalid payloads and unknown transactions, and abandons unexpected failures so Service Bus retries. Disposes only its processor, never the shared client. |

---

## 4. `BankConnect.Data` Project
**Purpose**: EF Core 8 data layer for MariaDB (Pomelo), implementing the repository contracts while keeping provider details isolated from the SOAP API. The shared DTOs are used directly as EF models with Fluent-API-only configuration; no EF or serialization attributes are added to `BankConnect.Abstractions`.

| Class | File | Job & Purpose |
| --- | --- | --- |
| **`BankConnectDbContext`** | `BankConnect.Data/BankConnectDbContext.cs` | `DbContext` with `Customers`, `Accounts`, `Transactions`, and `CustomerCredentials` sets. Configures keys (`ValueGeneratedNever`), string lengths, `decimal(18,2)` money columns, unique indexes on `Customer.Email`, `Account.Iban`, and `Transaction.IdempotencyKey`, query indexes on account/transaction lookups, `Balance`/`Status` concurrency tokens, the `Account -> Customer` foreign key with `Restrict` delete, and the one-to-one `CustomerCredentials -> Customer` foreign key with `Cascade` delete. |
| **`CustomerRepository`** | `Data/Repositories/CustomerRepository.cs` | Implements `ICustomerRepository`. Returns detached/`AsNoTracking()` data; `GetByEmailAsync` compares lowercased values; `CreateWithCredentialsAsync` adds the customer and credential to one context and persists them with a single `SaveChangesAsync`; `UpdateAsync` re-loads the tracked row and copies name/email/phone/`UpdatedAt` so `CreatedAt` is preserved. |
| **`CustomerCredentialRepository`** | `Data/Repositories/CustomerCredentialRepository.cs` | Implements `ICustomerCredentialRepository`. Reads with `AsNoTracking()`; creates and returns detached records; `UpdateHashAsync` replaces the hash/`UpdatedAt` or returns `null` for an unknown customer. |
| **`AccountRepository`** | `Data/Repositories/AccountRepository.cs` | Implements `IAccountRepository`. Creates accounts, looks up by IBAN (case-insensitive), and lists a customer's accounts ordered by `CreatedAt`. Read/create only; balance changes go through `TransactionRepository.SettlePendingAsync`. |
| **`TransactionRepository`** | `Data/Repositories/TransactionRepository.cs` | Implements `ITransactionRepository`. Creates `PENDING` transactions; deduplicates by `IdempotencyKey` with a pre-check plus unique-index `DbUpdateException` re-query (detaching the failed entry first); filters history by sender/receiver IBAN or the customer's account IBANs, inclusive date range, and status, ordered newest first. `SettlePendingAsync` tracks the transaction and both accounts, validates amount/accounts/status/currency/funds, moves balances and flips status in one `SaveChangesAsync`, retries bounded concurrency conflicts, and returns already-settled transactions unchanged. |
| **`BankConnectDataServiceCollectionExtensions`** | `Data/BankConnectDataServiceCollectionExtensions.cs` | `AddBankConnectData(IServiceCollection, IConfiguration)` reads `ConnectionStrings:DefaultConnection`, fails fast on a missing or `PLACEHOLDER_` value, configures Pomelo with the centralized MariaDB server version, and registers the context and repositories as scoped services. |
| **`BankConnectDbContextFactory`** | `Data/BankConnectDbContextFactory.cs` | `IDesignTimeDbContextFactory<BankConnectDbContext>` used by `dotnet ef`. Reads `ConnectionStrings__DefaultConnection` and falls back to a syntactically valid, non-connecting MariaDB connection string for migration generation. |
| **`BankConnectDataDefaults`** | `Data/BankConnectDataDefaults.cs` | Holds the only provider-specific runtime constants: the connection-string name, placeholder prefix, and MariaDB `ServerVersion`. |

Migration history is committed under `BankConnect.Data/Migrations`; there is no demo seed data.

---

## 5. `BankConnect.Tests` Project
**Purpose**: Automated xUnit test suite verifying unit-level validation and service logic, the real `BankConnect.Data` repositories through the EF Core InMemory provider, and full HTTP/SOAP 1.1 endpoint behavior.

| Class | File | Job & Purpose |
| --- | --- | --- |
| **`BankConnectApiFactory`** | `BankConnect.Tests/BankConnectApiFactory.cs` | `WebApplicationFactory<Program>` subclass that sets `Data:UseInMemoryStubs=true`, `Messaging:UseInMemoryStubs=true`, and deterministic `Auth:Jwt` issuer/audience/signing-key settings, so integration tests exercise the API (including auth) without MariaDB or Azure Service Bus. |
| **`ValidationTests`** | `BankConnect.Tests/ValidationTests.cs` | Unit tests for `RequestValidator`: tests positive/zero/negative amounts (`INVALID_AMOUNT`), supported/unsupported currencies, valid/invalid IBAN formats, identical `FromIban`/`ToIban`, GUID validation for `IdempotencyKey`, email syntax validation, and password length/blank rules including that valid passwords are not trimmed. |
| **`TransferServiceTests`** | `BankConnect.Tests/TransferServiceTests.cs` | Unit tests for `TransferService` using the in-memory stubs: verifies that `TransferMoneyAsync` creates a `PENDING` transaction, publishes exactly one `TransferRequestMessage`, leaves account balances untouched, returns the existing `TransactionId` when the same `IdempotencyKey` is sent twice, throws `ACCOUNT_NOT_FOUND` when an IBAN does not exist, throws `FORBIDDEN` when the source account belongs to another customer, throws `DUPLICATE_REQUEST` without leaking the ID when another customer owns an existing idempotency key, and returns `TRANSACTION_NOT_FOUND` for an unknown status lookup. |
| **`SoapEndpointIntegrationTests`** | `BankConnect.Tests/SoapEndpointIntegrationTests.cs` | Full in-memory HTTP integration tests using `BankConnectApiFactory` and `SoapEnvelopeBuilder`:<br>• Verifies `/CustomerService.svc?wsdl`, `/AccountService.svc?wsdl`, and `/TransferService.svc?wsdl` return valid WSDL XML documents.<br>• Verifies SOAP 1.1 `CreateCustomer` and `GetBalance` requests and `X-Correlation-ID` response header propagation.<br>• Verifies that sending a negative transfer amount returns an HTTP 500 SOAP 1.1 Fault containing `<detail><BankFault><Code>INVALID_AMOUNT</Code>...`.<br>• Verifies that an unexpected repository exception is transformed into a generic `INTERNAL_ERROR` SOAP Fault without leaking exception class names or stack traces.<br>• Verifies CORS preflight (`OPTIONS`) requests with `Origin` and `SOAPAction` headers. |
| **`DataTestDatabase`** | `BankConnect.Tests/Data/DataTestDatabase.cs` | Test helper that builds `DbContextOptions<BankConnectDbContext>` using the EF Core InMemory provider with a unique database name per call, so data-layer tests are isolated within the shared test process. |
| **`CustomerRepositoryTests`** | `BankConnect.Tests/Data/CustomerRepositoryTests.cs` | Exercises the real `CustomerRepository` against EF InMemory across separate contexts: create/read round-trip, case-insensitive `GetByEmailAsync` plus unknown-email `null`, `UpdateAsync` updating editable fields while preserving `CreatedAt`, and `UpdateAsync` returning `null` for an unknown ID. |
| **`CustomerCredentialRepositoryTests`** | `BankConnect.Tests/Data/CustomerCredentialRepositoryTests.cs` | Exercises `CustomerCredentialRepository` against EF InMemory: create/get round-trip, unknown-customer `null`, `UpdateHashAsync` replacing the hash and `UpdatedAt` (or returning `null`), `CreateWithCredentialsAsync` persisting both rows, and mismatched customer/credential IDs throwing before writing anything. |
| **`AccountRepositoryTests`** | `BankConnect.Tests/Data/AccountRepositoryTests.cs` | Exercises the real `AccountRepository`: create/read round-trip, case-insensitive `GetByIbanAsync` plus unknown-IBAN `null`, and `GetByCustomerIdAsync` returning only the requested customer's accounts ordered by `CreatedAt` (empty for an unknown customer). |
| **`TransactionRepositoryTests`** | `BankConnect.Tests/Data/TransactionRepositoryTests.cs` | Exercises the real `TransactionRepository`: `CreatePendingAsync` forces `PENDING` and deduplicates by `IdempotencyKey` without inserting a second row, ID/key lookups return matches or `null`, history filters by sender/receiver IBAN and owned-account customer IDs, applies an inclusive date range with case-insensitive status and newest-first ordering, returns empty on no matches, and proves transaction creation leaves account balances unchanged. The unique-index `DbUpdateException` race fallback is not covered because InMemory does not enforce unique indexes. |
| **`TransferSettlementTests`** | `BankConnect.Tests/Data/TransferSettlementTests.cs` | Exercises `TransactionRepository.SettlePendingAsync`: a pending transfer moves funds and marks `COMPLETED` with updated timestamps, a second call is idempotent and does not move funds again, insufficient funds/missing accounts/currency mismatch mark `FAILED` without changing balances, and an unknown transaction returns `null`. |



