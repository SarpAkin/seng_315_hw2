# BankConnect – Banking Customer Service Integration (SOAP API Layer)

This repository contains the **SOAP 1.1 API Layer** (`BankConnect.Api`), the **Shared Contracts & Abstractions Layer** (`BankConnect.Abstractions`), the **EF Core Data Layer** (`BankConnect.Data`) targeting MariaDB through Pomelo, and the **xUnit Test Suite** (`BankConnect.Tests`) built on **.NET 8**, **ASP.NET Core**, and **SoapCore (`1.2.1.18`)** using `DataContractSerializer`. A Docker setup builds the React SPA into the API image, so one container serves both the SPA and the SOAP endpoints.

---

## 1. Solution Structure

```text
BankConnect.sln
├── BankConnect.Abstractions/   # Shared DTOs & async interfaces for Data (EF Core) and Messaging (Azure Service Bus)
├── BankConnect.Data/           # EF Core 8 + Pomelo MariaDB repositories, DbContext, DI wiring, and migrations
├── BankConnect.Seeder/         # Optional console app that applies migrations and seeds demo customers, accounts, and transactions
├── BankConnect.Api/            # ASP.NET Core + SoapCore SOAP 1.1 endpoints, contracts, faults, validation, middleware, stubs
├── BankConnect.Tests/          # xUnit unit & integration tests (validation, idempotency, EF InMemory repositories, fault mapping, WSDL, transfer flow)
├── frontend/                   # React + Vite + TypeScript SPA (separate Node project, not in BankConnect.sln)
└── docs/                       # Sample SOAP 1.1 request/response XMLs, fault examples, and SoapUI import guide
```

---

## 2. How to Build, Run, and Test

### Build the solution
```bash
dotnet build BankConnect.sln
```

### Launch the backend (`dotnet run`)
The backend is the `BankConnect.Api` project. Run it from the repository root with:

```bash
dotnet run --project BankConnect.Api
```

This starts the SOAP host on **`http://localhost:5080`** (fixed in
`BankConnect.Api/Properties/launchSettings.json`) and serves the three WSDLs at
`http://localhost:5080/{CustomerService|AccountService|TransferService}.svc?wsdl`.

The API has two startup modes:

- **With MariaDB (default):** `Data:UseInMemoryStubs` is `false`, so you must provide
  `ConnectionStrings__DefaultConnection` and apply the migrations first — see
  [Configure the data layer (MariaDB)](#configure-the-data-layer-mariadb).
- **Without a database (demo/dev):** enable the in-memory stubs and skip MariaDB entirely:

  ```bash
  Data__UseInMemoryStubs=true dotnet run --project BankConnect.Api
  ```

  This also switches messaging to the logging publisher stub; see
  [Start the SOAP API server without a database](#start-the-soap-api-server-without-a-database).

Press `Ctrl+C` to stop the server.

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

### Database provider (MariaDB or Azure SQL)
MariaDB is the default and uses the committed EF migrations. To use Azure SQL, create an empty
database and set:

```bash
Data__Provider=SqlServer
ConnectionStrings__DefaultConnection="Server=tcp:<server>.database.windows.net,1433;Initial Catalog=...;..."
```

Run the seeder once before starting the API; it also inserts the demo data. The SQL Server path
uses `EnsureCreatedAsync`, so it creates the schema only in an empty database and does not keep a
migration history. Existing MariaDB migrations remain unchanged.

An Azure SQL connection string normally needs `Encrypt=True`; for Entra ID authentication add
`Authentication=Active Directory Default`. In Compose `.env` files, Compose interpolates `$` even
inside double quotes, so wrap values containing `$` in single quotes or escape each `$` as `$$`.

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
contains `PLACEHOLDER_`. After a successful run it writes a `demo-data-v1` row to the `SeedHistory`
table; later runs apply migrations, see the marker, and exit immediately without the demo lookups.
To force a re-seed of changed demo data, bump the marker name in `BankConnect.Seeder/Program.cs`
(for example `demo-data-v2`) or delete the `SeedHistory` row. The Docker local stack seeds
automatically; the manual command above is only needed when running the API from source.

### Start the SOAP API server without a database
For demos or local development without MariaDB, enable the in-memory repository stubs:

```bash
Data__UseInMemoryStubs=true dotnet run --project BankConnect.Api
```

The server listens on the fixed local address **`http://localhost:5080`** (configured in `BankConnect.Api/Properties/launchSettings.json`). The stubs seed demo customers, accounts, and one completed transaction; the MariaDB schema contains **no demo rows** unless you run `BankConnect.Seeder`.

### Run the React frontend
`frontend/` is a React + Vite + TypeScript project; it is intentionally **not** part of
`BankConnect.sln`. For hot-reload development, run the API and the Vite dev server separately:

```bash
# terminal 1 (from the repository root)
Data__UseInMemoryStubs=true dotnet run --project BankConnect.Api

# terminal 2
cd frontend
npm install
npm run dev
```

The Vite UI runs on **`http://localhost:5173`** and calls the API directly at
`http://localhost:5080` (CORS already allows that origin). See `frontend/README.md` for the full
script list and the `VITE_SOAP_BASE_URL` override. In the Docker stack below, the SPA is compiled
into the API image and served from the same origin, so no separate frontend server is needed.

### Run the full stack with Docker
The compose setup is split by concern into three files, so the same API image serves both a
database-backed local stack and a database-less deployment:

- `docker-compose.yml` — API only (deployment / shared base). Defaults to `Data__UseInMemoryStubs=true`
  so `docker compose up --build` runs with no database.
- `docker-compose.db.yml` — MariaDB plus the named `mariadb-data` volume, usable on its own.
- `docker-compose.seed.yml` — the one-shot seeder plus the local API wiring; it forces
  `Data__UseInMemoryStubs=false`, points the containers at `Server=mariadb`, and makes the API wait
  for the health-checked database and the completed seed.

The root `Dockerfile` has a `runtime` target that serves both the SPA and the SOAP endpoints, plus a
one-shot `seeder` target. `frontend-build` is only a Docker build stage; it compiles the SPA into
the API image's `wwwroot` and does not run as a service.

```bash
cp .env.example .env
# Generate a JWT signing key and paste it into Auth__Jwt__SigningKey in .env
# (the API fails fast in Production without a real key):
openssl rand -base64 48

# Local full stack: DB + migrations/seed + API
docker compose -f docker-compose.yml -f docker-compose.db.yml -f docker-compose.seed.yml up --build
```

Open `http://localhost:5080` for the SPA and the three WSDLs at
`http://localhost:5080/{CustomerService|AccountService|TransferService}.svc?wsdl`. Log in with
`ada.lovelace@example.com` or `grace.hopper@example.com` and the demo password `Demo1234!`. The
local stack applies migrations and seeds those customers plus their credentials before the API
starts.

- The published host port is configurable: set `API_PORT=443` (or any free port) in `.env` to serve
  on the HTTPS port. This is still plain HTTP, so terminate TLS in a reverse proxy in front of the
  API; `API_CONTAINER_PORT` changes the container-side listen port if needed.

- The API container connects with `Server=mariadb`, built from the `MARIADB_*` values in `.env`.
  Host-side `dotnet run` keeps using the `ConnectionStrings__DefaultConnection` value with
  `Server=localhost`; do not reuse that value inside Docker.
- The seeder is a dependency, so it still starts on every local `up`, but once the `SeedHistory`
  `demo-data-v1` marker exists it applies pending migrations and exits immediately.
- `Messaging__UseInMemoryStubs` defaults to `true` in compose, so Azure Service Bus is not needed.
  Set it to `false` only together with a real `ServiceBus__ConnectionString`.
- `docker compose -f docker-compose.yml -f docker-compose.db.yml -f docker-compose.seed.yml down -v`
  removes the MariaDB volume (and with it the demo data and the seed marker); the next `up`
  recreates and reseeds the database.
- Database only (for host-side `dotnet run` against `localhost`):
  `docker compose -f docker-compose.db.yml up -d`.
- Deployment (API only, in-memory stubs): `docker compose up --build`. For a deployment backed by an
  external MariaDB, set `Data__UseInMemoryStubs=false` and provide a `ConnectionStrings__DefaultConnection`.
  Schema migrations for that external database are handled outside this repository.
- The image build uses the .NET 10 SDK because `global.json` requires it, while the runtime image is
  `aspnet:8.0` and all projects target `net8.0`. The runtime stays on .NET 8 because Pomelo 9 pins
  EF Core 9 and there is no Pomelo 10 release.

---

## 3. WSDL URLs & Operations

| Service | Endpoint | WSDL URL | XML Namespace | Operations |
| --- | --- | --- | --- | --- |
| **CustomerService** | `/CustomerService.svc` | `http://localhost:5080/CustomerService.svc?wsdl` | `http://bankconnect.example/customer` | `Login`, `CreateCustomer`, `GetCustomer`, `UpdateCustomer` |
| **AccountService** | `/AccountService.svc` | `http://localhost:5080/AccountService.svc?wsdl` | `http://bankconnect.example/account` | `OpenAccount`, `GetBalance`, `GetAccountsByCustomer` |
| **TransferService** | `/TransferService.svc` | `http://localhost:5080/TransferService.svc?wsdl` | `http://bankconnect.example/transfer` | `TransferMoney`, `GetTransferStatus`, `GetTransactionHistory` |

> **Authentication:** `Login` verifies the password against the `CustomerCredentials` table and,
> on success, returns an 8-hour HS256 JWT (`AccessToken`, `TokenType = Bearer`, `ExpiresAtUtc`).
> `Login`, `CreateCustomer`, and the WSDL stay anonymous. Every other operation requires
> `Authorization: Bearer <token>` and verifies that the token subject owns the requested
> customer, account, or transaction. Missing/expired tokens return `UNAUTHENTICATED`; valid tokens
> for another customer's data return `FORBIDDEN`. Tokens are stored in `localStorage` by the demo SPA
> and there is no server-side revocation or refresh flow: production deployments must terminate TLS
> in front of the API and treat the token lifetime as the session lifetime.

### Fault Contract (`http://bankconnect.example/faults`)
All operations declare `[FaultContract(typeof(BankFault))]`. Business and unexpected errors return a SOAP 1.1 `<s:Fault>` containing `<detail><BankFault>` with:
- `Code`: `INVALID_AMOUNT`, `ACCOUNT_NOT_FOUND`, `CUSTOMER_NOT_FOUND`, `DUPLICATE_REQUEST`, `VALIDATION_ERROR`, `INVALID_CREDENTIALS`, `UNAUTHENTICATED`, `FORBIDDEN`, `TRANSACTION_NOT_FOUND`, or `INTERNAL_ERROR`
- `Message`: Human-readable error summary (stack traces are never leaked)
- `CorrelationId`: Per-request correlation ID (`X-Correlation-ID`)

> Authentication failures are still SOAP faults. SoapCore sets HTTP `401` for a missing/invalid
> token and HTTP `403` for a processor-level authorization denial, while ownership `FORBIDDEN`
> faults raised by the services return HTTP `500`. Clients must branch on `<Code>`, not the HTTP
> status.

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
- **Money movement**: `CreatePendingAsync` only persists `PENDING` transactions.
  `ITransactionRepository.SettlePendingAsync` is the single method that moves balances: it
  validates the accounts and funds, debits the source, credits the destination, and flips the
  transaction to `COMPLETED` or `FAILED` in one `SaveChangesAsync` unit of work. It is idempotent,
  so duplicate/replayed messages never move funds twice.
- **Test coverage**: the EF Core InMemory tests under `BankConnect.Tests/Data` verify create/read,
  case-insensitive email and IBAN lookups, customer-account ownership ordering, `PENDING` forcing,
  idempotent deduplication, history filtering/ordering, balance immutability on creation, and
  atomic/idempotent settlement (success, duplicate delivery, insufficient funds, missing accounts,
  unknown transactions, and currency mismatch).

### Messaging Layer (Azure Service Bus) — implemented

The producer and consumer live in `BankConnect.Api/Messaging` and are registered with
`AddServiceBusTransferMessaging(builder.Configuration)` when the messaging stub is disabled.

- **Producer** (`ServiceBusTransferQueue`): publishes `TransferRequestMessage` to
  `ServiceBus:TransferQueueName` with `MessageId = TransactionId`, the request `CorrelationId`, and
  `ContentType = application/json`. It shares a DI-owned `ServiceBusClient`/`ServiceBusSender`.
- **Consumer** (`TransferConsumer`): a `BackgroundService` inside the API host that reads the queue
  with `AutoCompleteMessages = false`. It deserializes the message, resolves a scoped
  `ITransactionRepository`, and calls `SettlePendingAsync`:
  - `COMPLETED`/`FAILED` settlements are completed; business failures are logged but not retried.
  - Unknown transactions and invalid payloads are dead-lettered.
  - Unexpected errors abandon the message so Service Bus redelivers it (at-least-once).
  - The processor is disposed on shutdown; the shared `ServiceBusClient` stays owned by DI.
- **Configuration**:
  - `ServiceBus:ConnectionString` (env `ServiceBus__ConnectionString`) — required in real mode;
    startup fails fast if it is missing or still contains `PLACEHOLDER_`.
  - `ServiceBus:TransferQueueName` (env `ServiceBus__TransferQueueName`) — defaults to
    `transfer-requests`.
  - `Messaging:UseInMemoryStubs` (env `Messaging__UseInMemoryStubs`) — set `true` to use
    `LoggingTransferRequestPublisher` without Azure. It defaults to the value of
    `Data:UseInMemoryStubs`, so the documented `Data__UseInMemoryStubs=true` demo also stubs
    messaging. `Data:UseInMemoryStubs=true` with `Messaging:UseInMemoryStubs=false` is rejected at
    startup because the consumer cannot settle against in-memory data stubs.
- **Production note**: the consumer currently runs inside the SOAP API host. It should move to a
  dedicated Worker process before production scale-out.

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

// Data and messaging: in-memory stubs for tests/dev, EF Core + MariaDB and Azure Service Bus otherwise.
var useDataStubs = builder.Configuration.GetValue<bool>("Data:UseInMemoryStubs");
var useMessagingStubs = builder.Configuration.GetValue<bool?>("Messaging:UseInMemoryStubs") ?? useDataStubs;

if (useDataStubs)
{
    builder.Services.AddInMemoryStubs();
}
else
{
    builder.Services.AddBankConnectData(builder.Configuration);
}

if (useMessagingStubs)
{
    builder.Services.AddLoggingTransferPublisherStub();
}
else
{
    builder.Services.AddServiceBusTransferMessaging(builder.Configuration);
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

