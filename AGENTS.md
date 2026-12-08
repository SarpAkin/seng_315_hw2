# AGENTS.md

## Project shape
BankConnect is a **SOAP 1.1 API layer** for a banking integration, not a full backend.

- `BankConnect.Abstractions/` — dependency-free DTOs and interfaces; the contract boundary for the Data (EF Core) and Messaging (Azure Service Bus) layers. Keep it free of external package references and mapping/serialization attributes.
- `BankConnect.Data/` — EF Core 8 + Pomelo MariaDB implementation of the `I*Repository` contracts (including `ICustomerCredentialRepository`), `BankConnectDbContext`, Fluent-API model configuration, DI extension, design-time factory, and committed migrations.
- `BankConnect.Api/` — ASP.NET Core + SoapCore `1.2.1.18`, `DataContractSerializer`, endpoints, faults, validation, in-memory stubs.
- `BankConnect.Tests/` — xUnit unit tests, EF Core InMemory data-layer repository tests under `Data/`, plus in-process SOAP integration tests via `BankConnectApiFactory : WebApplicationFactory<Program>`, which enables `Data:UseInMemoryStubs`.
- `docs/class-reference.md` is the detailed class/lifecycle map; `README.md` has the operation and WSDL tables.

## Commands (run from repo root)
```bash
dotnet build BankConnect.sln
dotnet test BankConnect.sln
dotnet test BankConnect.sln --filter FullyQualifiedName~ValidationTests      # one test class
dotnet test BankConnect.sln --filter FullyQualifiedName~BankConnect.Tests.Data  # EF InMemory data-layer tests
dotnet test BankConnect.sln --filter FullyQualifiedName~TransferMoney_ValidRequest  # one test
Data__UseInMemoryStubs=true dotnet run --project BankConnect.Api             # no database, demo stubs
dotnet run --project BankConnect.Api                                         # requires ConnectionStrings__DefaultConnection

# EF migrations (requires dotnet-ef 8.0.33: dotnet tool install --global dotnet-ef --version 8.0.33)
dotnet ef migrations add <Name> --project BankConnect.Data --startup-project BankConnect.Data --output-dir Migrations
dotnet ef database update --project BankConnect.Data --startup-project BankConnect.Data
dotnet ef migrations has-pending-model-changes --project BankConnect.Data --startup-project BankConnect.Data
```
- SDK is pinned in `global.json` (`8.0.0`, `rollForward: latestFeature`); target framework is `net8.0`. Do not bump the SDK, TFM, or SoapCore version without reason.
- Port `5080` is fixed in `BankConnect.Api/Properties/launchSettings.json`.
- WSDLs: `http://localhost:5080/{CustomerService|AccountService|TransferService}.svc?wsdl`.

## Non-obvious rules
- `TransferMoney` **never moves money**. It validates, deduplicates by `IdempotencyKey` (normalized `Guid` `"D"`), persists a `PENDING` transaction via `CreatePendingAsync`, and publishes `TransferRequestMessage`. Balance changes belong to the async consumer; `TransferServiceTests` still asserts that `TransferMoney` leaves balances unchanged.
- All business/validation failures must throw `BankFaultException` (`BankConnect.Api/Faults/BankFaultException.cs`). `BankFaultExceptionTransformer` maps it to SOAP 1.1 `<detail><BankFault>`. Unexpected exceptions become `INTERNAL_ERROR`; never leak exception messages or stack traces to clients.
- Declare `[FaultContract(typeof(BankFault))]` on every operation. Add `[DataMember]` attributes with explicit `Name`, `Order`, and `IsRequired` so WSDL output stays deterministic.
- Centralize endpoints, namespaces, and SOAPAction URIs in `Contracts/SoapConstants.cs`; build test SOAP XML with `Contracts/SoapEnvelopeBuilder.cs` instead of raw strings.
- Adding a SOAP service requires: contracts in `Contracts/`, registration and `UseSoapEndpoint<T>()` in `Program.cs`, implementation in `Services/`.
- `public partial class Program { }` at the end of `Program.cs` exists only for `WebApplicationFactory<Program>`; keep it.
- The real Data layer is `BankConnect.Data` (EF Core 8 + Pomelo MariaDB). `Program.cs` registers `AddBankConnectData(builder.Configuration)` when `Data:UseInMemoryStubs` is false, and `AddInMemoryStubs()` when it is true. Tests set the switch through `BankConnectApiFactory`; the API's `appsettings.json` defaults it to false.
- Messaging is implemented in `BankConnect.Api/Messaging`. `Program.cs` gates it: `Messaging:UseInMemoryStubs` defaults to `Data:UseInMemoryStubs`; when true it registers `AddLoggingTransferPublisherStub()`, otherwise `AddServiceBusTransferMessaging(...)` (producer + hosted `TransferConsumer`). `Data:UseInMemoryStubs=true` with `Messaging:UseInMemoryStubs=false` throws at startup because the consumer cannot settle against data stubs. `ServiceBus:ConnectionString` is validated on start; a missing/`PLACEHOLDER_` value fails fast. The consumer is hosted inside the API for now; it should move to a Worker process later.
- `ITransactionRepository.SettlePendingAsync` is the **only** interface method allowed to modify account balances. It settles a `PENDING` transaction atomically (transaction + both accounts in one `SaveChangesAsync`), is idempotent for already `COMPLETED`/`FAILED` transactions, marks business failures `FAILED` without moving funds, and returns `null` for unknown transactions. `InMemoryTransactionRepository` throws `NotSupportedException`; the consumer is never registered in stub mode.
- EF model configuration is Fluent-API only in `BankConnectDbContext`; do not add EF/data-annotation/serialization attributes to `BankConnect.Abstractions` DTOs. Column names must stay identical to the DTO property names; keys are `ValueGeneratedNever()` because services assign GUIDs.
- Schema comes from committed migrations in `BankConnect.Data/Migrations`; there is **no demo seed data** in MariaDB. `appsettings.json` keeps a `PLACEHOLDER_` connection string and `AddBankConnectData` throws a clear `InvalidOperationException` if it is missing or still a placeholder. Supply the real value via `ConnectionStrings__DefaultConnection`.
- Repositories return detached/`AsNoTracking()` data and enforce transaction idempotency with a unique index on `IdempotencyKey` plus a `DbUpdateException` re-query. Do not rely only on the service's pre-check. `SettlePendingAsync` is the deliberate exception: it tracks the transaction and both accounts, uses `Balance`/`Status` concurrency tokens, and clears the tracker before returning. Provider setup belongs only in `BankConnectDataServiceCollectionExtensions`, `BankConnectDataDefaults`, and `BankConnectDbContextFactory`; repositories use plain LINQ.
- Integration tests share singleton stubs and seeded demo data (`InMemoryCustomerRepository`/`InMemoryAccountRepository`/`InMemoryTransactionRepository` constants). Use unique emails and GUIDs in new tests. The demo IDs are stub-only after this change.
- Data-layer repository tests under `BankConnect.Tests/Data` use the EF Core InMemory provider against the real `BankConnect.Data` repositories, with a unique database name per test. InMemory does not enforce unique indexes or FKs, so the `DbUpdateException` race fallback in `TransactionRepository.CreatePendingAsync` is not covered; only the normal idempotency pre-check is.
- Some tests intentionally trigger SOAP faults, so SoapCore/ASP.NET logs red errors during a fully passing run.
- Preserve middleware order in `Program.cs`: global fault fallback → correlation ID → routing/CORS → OPTIONS short-circuit → SOAP endpoints. Error handling depends on it.

## Conventions
- `Nullable` and `ImplicitUsings` are enabled. There is no formatter, linter, or CI config in the repo; `dotnet test BankConnect.sln` is the verification step.

## Frontend (`frontend/`)
- React + Vite + TypeScript SPA, deliberately **not** in `BankConnect.sln`. Commands run from `frontend/`:
  ```bash
  npm install
  npm run dev        # http://localhost:5173 (strictPort)
  npm run typecheck
  npm run test       # Vitest + jsdom
  npm run build
  npm run lint       # Oxlint
  ```
- The SPA calls the API directly at `http://localhost:5080` (`VITE_SOAP_BASE_URL` overrides it); there is no Vite proxy and no `wwwroot` hosting. `http://localhost:5173` is in `Cors:AllowedOrigins`, so changing the UI host/port requires an API CORS update.
- Auth is real JWT bearer auth, not a demo stub. `Login` verifies the password against `CustomerCredentials` with `PasswordHasher<CustomerCredentialDto>` and returns an 8-hour HS256 token whose `sub` is the customer GUID. `Login`, `CreateCustomer`, and WSDL are `[AllowAnonymous]`; every other SOAP operation carries `[Authorize]` on the interface method and must verify the token subject owns the target CustomerId/IBAN/transaction (`FORBIDDEN` otherwise). Failures: missing/expired token → `UNAUTHENTICATED`; unknown email and wrong password both → `INVALID_CREDENTIALS`; missing transaction → `TRANSACTION_NOT_FOUND`. Auth failures are SOAP faults; SoapCore uses HTTP 401 for a missing/invalid token and 403 for processor-level denials, but service ownership `FORBIDDEN` faults are HTTP 500, so clients must key off `BankFault.Code`. `Auth__Jwt__SigningKey` must be at least 32 UTF-8 bytes in Production (Development falls back to an ephemeral per-process key); deployment must terminate TLS in front of the API. Tokens live in `localStorage`; there is no refresh or server-side revocation.
- `Program.cs` must keep `app.UseAuthentication()` after the OPTIONS short-circuit and before `UseSoapEndpoint`, and must keep the `AuthorizeOperationMessageProcessor` path dictionary keys lower-case. `MapInboundClaims = false` is required so the `sub` claim keeps its short name.
- `CustomerCredentialDto`/`CustomerCredentials` stay separate from `CustomerDto`; never add a hash field to `CustomerDto`, `CustomerContract`, or any SOAP response. `CreateWithCredentialsAsync` persists customer + credential in one `SaveChangesAsync` (single transaction). The demo password is the single constant `DemoCredentials.DemoPassword` (`Demo1234!`) shared by the seeder, stubs, tests, and docs. Only demo customers are credential-backfilled; other pre-migration customers cannot log in until a provisioning/reset flow is added.
- Docker compose is split by concern: `docker-compose.yml` is the API-only deployment base (`Data__UseInMemoryStubs=true` by default, so `docker compose up --build` needs no database), `docker-compose.db.yml` is standalone MariaDB + the `mariadb-data` volume, and `docker-compose.seed.yml` overlays the `seeder` plus local `api` wiring (forces `Data__UseInMemoryStubs=false`, `Server=mariadb`, and `depends_on` ordering). The local full stack is `docker compose -f docker-compose.yml -f docker-compose.db.yml -f docker-compose.seed.yml up --build`; keep that `-f` order and the `name: bankconnect`/`container_name` values so the project and volume match. The seeder skips repeat demo lookups via a `SeedHistory` marker row (`demo-data-v1`, constant in `BankConnect.Seeder/Program.cs`); bump it or delete the row to force a re-seed. `SeedHistory` lives in `BankConnect.Data`, not `BankConnect.Abstractions`.
- Stub-mode transfers never settle (the consumer is disabled), so the UI must keep explaining why they stay `PENDING`.
- SOAP requests are built as strings with strict XML escaping and parsed with `DOMParser` by local name (tolerating a missing `*Result` wrapper). Keep the client-side validation rules in sync with `BankConnect.Api/Validation/RequestValidator.cs`.
