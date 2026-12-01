# AGENTS.md

## Project shape
BankConnect is a **SOAP 1.1 API layer** for a banking integration, not a full backend.

- `BankConnect.Abstractions/` — dependency-free DTOs and interfaces; the contract boundary for the separate Data (EF Core) and Messaging (Azure Service Bus) teams. Keep it free of external package references.
- `BankConnect.Api/` — ASP.NET Core + SoapCore `1.2.1.18`, `DataContractSerializer`, endpoints, faults, validation, in-memory stubs.
- `BankConnect.Tests/` — xUnit unit tests plus in-process SOAP integration tests via `WebApplicationFactory<Program>`.
- `docs/class-reference.md` is the detailed class/lifecycle map; `README.md` has the operation and WSDL tables.

## Commands (run from repo root)
```bash
dotnet build BankConnect.sln
dotnet test BankConnect.sln
dotnet test BankConnect.sln --filter FullyQualifiedName~ValidationTests      # one test class
dotnet test BankConnect.sln --filter FullyQualifiedName~TransferMoney_ValidRequest  # one test
dotnet run --project BankConnect.Api                                         # listens on http://localhost:5080
```
- SDK is pinned in `global.json` (`8.0.0`, `rollForward: latestFeature`); target framework is `net8.0`. Do not bump the SDK, TFM, or SoapCore version without reason.
- Port `5080` is fixed in `BankConnect.Api/Properties/launchSettings.json`.
- WSDLs: `http://localhost:5080/{CustomerService|AccountService|TransferService}.svc?wsdl`.

## Non-obvious rules
- `TransferMoney` **never moves money**. It validates, deduplicates by `IdempotencyKey` (normalized `Guid` `"D"`), persists a `PENDING` transaction via `CreatePendingAsync`, and publishes `TransferRequestMessage`. Balance changes belong to the downstream messaging worker; tests assert balances are unchanged.
- All business/validation failures must throw `BankFaultException` (`BankConnect.Api/Faults/BankFaultException.cs`). `BankFaultExceptionTransformer` maps it to SOAP 1.1 `<detail><BankFault>`. Unexpected exceptions become `INTERNAL_ERROR`; never leak exception messages or stack traces to clients.
- Declare `[FaultContract(typeof(BankFault))]` on every operation. Add `[DataMember]` attributes with explicit `Name`, `Order`, and `IsRequired` so WSDL output stays deterministic.
- Centralize endpoints, namespaces, and SOAPAction URIs in `Contracts/SoapConstants.cs`; build test SOAP XML with `Contracts/SoapEnvelopeBuilder.cs` instead of raw strings.
- Adding a SOAP service requires: contracts in `Contracts/`, registration and `UseSoapEndpoint<T>()` in `Program.cs`, implementation in `Services/`.
- `public partial class Program { }` at the end of `Program.cs` exists only for `WebApplicationFactory<Program>`; keep it.
- Real Data/Messaging layers are not present. Only in-memory stubs are wired through `Stubs/StubServiceCollectionExtensions.AddInMemoryStubs()`; replace that single call when integrating real implementations. `appsettings.json` connection strings are placeholders and tests require no external services.
- Integration tests share singleton stubs and seeded demo data (`InMemoryCustomerRepository`/`InMemoryAccountRepository`/`InMemoryTransactionRepository` constants). Use unique emails and GUIDs in new tests.
- Some tests intentionally trigger SOAP faults, so SoapCore/ASP.NET logs red errors during a fully passing run.
- Preserve middleware order in `Program.cs`: global fault fallback → correlation ID → routing/CORS → OPTIONS short-circuit → SOAP endpoints. Error handling depends on it.

## Conventions
- `Nullable` and `ImplicitUsings` are enabled. There is no formatter, linter, or CI config in the repo; `dotnet test BankConnect.sln` is the verification step.
