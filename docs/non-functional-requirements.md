# BankConnect — Non-Functional Requirements Specification

This document defines the **non-functional requirements (NFRs)** — quality attributes, operational constraints, reliability guarantees, security boundaries, and architectural standards — of the **BankConnect** system.

---

## 1. Reliability, Data Consistency & Fault Tolerance

| ID | Attribute | Specification & Current Enforcement |
| --- | --- | --- |
| **NFR-REL-01** | **Transfer Idempotency** | Duplicate `TransferMoney` requests carrying the same `IdempotencyKey` must never create duplicate ledger rows or double-debit an account. Enforced at **three layers**: (1) service-level pre-check (`GetByIdempotencyKeyAsync`), (2) MariaDB unique index (`IX_Transactions_IdempotencyKey`), and (3) `DbUpdateException` race-condition re-query fallback in `TransactionRepository.CreatePendingAsync`. |
| **NFR-REL-02** | **Atomic Balance Settlement** | Balance modifications must occur exclusively inside `ITransactionRepository.SettlePendingAsync`, updating the source account, destination account, and transaction status within a **single atomic `SaveChangesAsync()` database transaction**. |
| **NFR-REL-03** | **Optimistic Concurrency Control** | Concurrent transfers touching the same accounts or transaction must not cause lost updates or double settlement. Enforced via EF Core concurrency tokens on `Accounts.Balance` and `Transactions.Status` with up to **3 automatic retry attempts** on `DbUpdateConcurrencyException`. |
| **NFR-REL-04** | **Reliable Message Handling** | `TransferConsumer` uses manual message settlement (`AutoCompleteMessages = false`):<br>• Valid/settled (`COMPLETED` or business `FAILED`) messages are explicitly **completed**.<br>• Malformed JSON payloads or unknown `TransactionId` references are **dead-lettered** (no infinite retry loops).<br>• Unexpected transient failures **abandon** the message so Azure Service Bus redelivers it. |
| **NFR-REL-05** | **Referential Integrity** | Database foreign key `FK_Accounts_Customers_CustomerId` enforces `ON DELETE RESTRICT`, preventing deletion of customers who still own accounts. |
| **NFR-REL-06** | **Deterministic Startup Fail-Fast** | Invalid runtime configurations must fail immediately at startup rather than silently misbehaving at request time:<br>• Missing or `PLACEHOLDER_` `ConnectionStrings:DefaultConnection` throws when real data is enabled.<br>• Missing or `PLACEHOLDER_` `ServiceBus:ConnectionString` fails `ValidateOnStart()` when real messaging is enabled.<br>• Combining `Data:UseInMemoryStubs=true` with `Messaging:UseInMemoryStubs=false` throws at startup. |

---

## 2. Security & Data Protection

| ID | Attribute | Specification & Current Enforcement |
| --- | --- | --- |
| **NFR-SEC-01** | **No Secrets in Source Code** | Database credentials and Azure Service Bus connection strings must never be committed. `appsettings.json` stores `PLACEHOLDER_*` sentinel values; real credentials are injected exclusively via environment variables (`ConnectionStrings__DefaultConnection`, `ServiceBus__ConnectionString`) or `.env` files ignored by Git. |
| **NFR-SEC-02** | **Safe Error Handling (No Information Leakage)** | Unexpected exceptions inside SOAP operations or the ASP.NET Core HTTP pipeline must never expose internal exception messages, SQL errors, or stack traces to clients. `BankFaultExceptionTransformer` and the global fallback middleware in `Program.cs` map unexpected errors to generic `INTERNAL_ERROR` faults while logging full details server-side. |
| **NFR-SEC-03** | **Controlled Cross-Origin Access (CORS)** | Browser access to SOAP endpoints is governed by `Cors:AllowedOrigins` in `appsettings.json` (`SoapCorsPolicy`), permitting only `GET`, `POST`, `OPTIONS` and required headers (`Content-Type`, `SOAPAction`, `X-Correlation-ID`, `Accept`, `Authorization`), while exposing `X-Correlation-ID` to clients. Preflight `OPTIONS` requests short-circuit with HTTP `204 No Content`. |
| **NFR-SEC-04** | **XML Injection Prevention** | The frontend SOAP client (`frontend/src/api/xml.ts`) must strictly XML-escape all interpolated user values before constructing SOAP envelopes, and the backend fallback fault builder uses `XDocument`/`XmlWriter` via `SoapEnvelopeBuilder`. |
| **NFR-SEC-05** | **Explicit Authentication Scope Boundary** | `CustomerService.Login` is explicitly documented as a **demo-only stub** (email lookup + any non-empty password, no password hashing, no JWT/cookie auth). Production deployment would require replacing this stub with proper authentication/authorization (e.g., WS-Security or OAuth2/OIDC bearer tokens) before exposing to untrusted networks. |

---

## 3. Interoperability & Standards Compliance

| ID | Attribute | Specification & Current Enforcement |
| --- | --- | --- |
| **NFR-INT-01** | **SOAP 1.1 & WSDL 1.1 Compatibility** | All backend services adhere to SOAP 1.1 over HTTP using `SoapCore 1.2.1.18` with `SoapSerializer.DataContractSerializer`, producing WSDLs importable directly by SoapUI and standard WCF/SOAP clients. |
| **NFR-INT-02** | **Deterministic XML Contract Stability** | All `[ServiceContract]`, `[OperationContract]`, `[FaultContract(typeof(BankFault))]`, `[DataContract]`, and `[DataMember]` attributes specify explicit `Namespace`, `Name`, `Order`, and `IsRequired` metadata centralized in `SoapConstants`, preventing accidental WSDL breaking changes. |
| **NFR-INT-03** | **Standardized Async Message Format** | `TransferRequestMessage` is serialized as UTF-8 JSON (`ContentType = "application/json"`) over Azure Service Bus with `MessageId = TransactionId` and `CorrelationId` set on broker metadata properties. |
| **NFR-INT-04** | **Consistent Financial Precision & Timezones** | Monetary values use fixed-point `decimal(18,2)` in both C# (`decimal`) and MariaDB to prevent floating-point rounding errors. All timestamps are stored and exchanged in **UTC** (`DateTime.UtcNow`, `datetime(6)`). |

---

## 4. Observability & Traceability

| ID | Attribute | Specification & Current Enforcement |
| --- | --- | --- |
| **NFR-OBS-01** | **End-to-End Correlation Tracing** | Every incoming HTTP request is assigned or preserves an `X-Correlation-ID` via `CorrelationIdMiddleware`. This ID is echoed in the HTTP response header, attached to `ILogger.BeginScope`, included inside `<BankFault><CorrelationId>`, and forwarded inside `TransferRequestMessage.CorrelationId` and `ServiceBusMessage.CorrelationId` so API logs and async consumer logs can be correlated. |
| **NFR-OBS-02** | **Structured Logging** | All layers use Microsoft's `ILogger<T>` abstraction with structured named parameters (`TransactionId`, `CustomerId`, `FaultCode`, `CorrelationId`, `FailureReason`) and configurable log levels per namespace in `appsettings.json`. |

---

## 5. Performance & Scalability

| ID | Attribute | Specification & Current Enforcement |
| --- | --- | --- |
| **NFR-PRF-01** | **Non-Blocking Transfer Acceptance** | `TransferMoney` decouples request ingestion from balance settlement by writing a `PENDING` row and enqueueing a message asynchronously, keeping SOAP response latency low and independent of settlement contention. |
| **NFR-PRF-02** | **Horizontal Worker Decoupling Readiness** | Because settlement is triggered solely via Azure Service Bus messages and `ITransactionRepository.SettlePendingAsync`, `TransferConsumer` (currently hosted inside `BankConnect.Api`) can be extracted into an independently scalable Worker process without changing the SOAP API or database contracts. |
| **NFR-PRF-03** | **Database Query Efficiency** | All read repositories use `AsNoTracking()` (returning detached DTOs to minimize EF Core change-tracker overhead). Frequently queried columns are indexed: `Customers.Email` (unique), `Accounts.Iban` (unique), `Accounts.CustomerId`, `Transactions.IdempotencyKey` (unique), `Transactions.FromIban`, `Transactions.ToIban`, and `Transactions.CreatedAt`. |
| **NFR-PRF-04** | **Compiled Input Validation** | `RequestValidator` uses C# source-generated `[GeneratedRegex]` patterns for IBAN and email validation to avoid runtime regex recompilation overhead. |

---

## 6. Maintainability, Modularity & Testability

| ID | Attribute | Specification & Current Enforcement |
| --- | --- | --- |
| **NFR-MNT-01** | **Clean Layered Dependency Boundary** | `BankConnect.Abstractions` is strictly free of external NuGet packages, EF Core attributes, and SOAP serialization attributes. `BankConnect.Api` and `BankConnect.Data` depend on `BankConnect.Abstractions`, keeping persistence, messaging, and SOAP transport decoupled. |
| **NFR-MNT-02** | **Fluent-API-Only Persistence Mapping** | All EF Core table names, column lengths, precisions, indexes, foreign keys, and concurrency tokens are isolated inside `BankConnectDbContext.OnModelCreating`, and provider setup is isolated to `BankConnectDataServiceCollectionExtensions`, `BankConnectDataDefaults`, and `BankConnectDbContextFactory`. |
| **NFR-MNT-03** | **Comprehensive Automated Verification** | Quality is verified across four automated test categories:<br>• **Validation & Unit Tests**: `ValidationTests`, `TransferServiceTests`.<br>• **Data & Settlement Tests**: EF Core InMemory tests in `BankConnect.Tests/Data/*` covering repositories and settlement edge cases.<br>• **In-Process SOAP Integration Tests**: `SoapEndpointIntegrationTests` via `BankConnectApiFactory : WebApplicationFactory<Program>`.<br>• **Frontend Verification**: `npm run typecheck`, `npm run test` (Vitest + jsdom), `npm run lint` (Oxlint), and `npm run build`. |
| **NFR-MNT-04** | **Middleware Pipeline Ordering Guarantee** | `Program.cs` enforces a deterministic middleware order (Global Fallback -> CorrelationId -> Routing/CORS -> Static SPA Files -> OPTIONS Short-Circuit -> SOAP Endpoints -> SPA Fallback) to guarantee consistent fault formatting, CORS behavior, and deep-link routing. |

---

## 7. Portability & Deployability

| ID | Attribute | Specification & Current Enforcement |
| --- | --- | --- |
| **NFR-DEP-01** | **Pinned Runtime & SDK Tooling** | Solution targets `net8.0` with `.NET SDK 8.0.x` pinned via `global.json` (`rollForward: latestFeature`). Frontend uses Node.js 20+ with Vite `strictPort: true` (`http://localhost:5173`) to avoid silent port drift against the CORS allowlist. |
| **NFR-DEP-02** | **Containerized Multi-Service Orchestration** | `Dockerfile` and a concern-split compose set provide repeatable, one-command startup. `docker-compose.yml` is the API-only deployment base (in-memory stubs by default); `docker-compose.db.yml` is standalone MariaDB with the named volume; `docker-compose.seed.yml` overlays the one-shot seeder and local wiring. The local stack runs `docker compose -f docker-compose.yml -f docker-compose.db.yml -f docker-compose.seed.yml up --build` with strict dependency ordering: `mariadb` (waits until `service_healthy`) -> `seeder` (runs migrations & seed until `service_completed_successfully`, then skips via the `SeedHistory` marker on later runs) -> `api` (serves both SOAP endpoints and the compiled React SPA from `wwwroot` on fixed port `5080`). |
| **NFR-DEP-03** | **Local Standalone Developer Ergonomics** | Developers can run and test the full API + SPA without MariaDB or Azure Service Bus by setting `Data__UseInMemoryStubs=true`. |

---

## 8. Usability & Developer Experience

| ID | Attribute | Specification & Current Enforcement |
| --- | --- | --- |
| **NFR-USA-01** | **Client/Server Validation Parity** | Frontend validation rules (`frontend/src/utils/validation.ts`) stay synchronized with `BankConnect.Api/Validation/RequestValidator.cs` so users receive immediate inline feedback before a SOAP call fails. |
| **NFR-USA-02** | **Transparent Async Transfer Feedback** | The frontend `TransferStatusTracker` clearly communicates asynchronous transfer status (`PENDING`, `COMPLETED`, `FAILED` with `FailureReason`) and explicitly explains why transfers remain `PENDING` when messaging stubs are active. |
| **NFR-USA-03** | **Self-Documenting API Artifacts** | The repository includes complete sample SOAP 1.1 request/response XMLs (`docs/*-samples.xml`), SoapUI import instructions (`docs/soapui-setup.md`), class architecture reference (`docs/class-reference.md`), and entity schema docs (`docs/entity-structure.md`). |
