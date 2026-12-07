# SoapUI Setup Guide for BankConnect SOAP API

## 1. Start the API Server

For a database-backed run, supply a MariaDB connection string and apply the committed migration
before starting the API (see `README.md` for full details):

```bash
ConnectionStrings__DefaultConnection="Server=localhost;Port=3306;Database=bankconnect;User=...;Password=..." \
  dotnet run --project BankConnect.Api
```

For a no-database demo that uses the seeded in-memory stubs:

```bash
Data__UseInMemoryStubs=true dotnet run --project BankConnect.Api
```

The API listens on the fixed local port **`http://localhost:5080`** (configured in `BankConnect.Api/Properties/launchSettings.json`).

---

## 2. WSDL URLs
Each SOAP 1.1 service exposes its WSDL definition at `?wsdl`:

| Service | Endpoint URL | WSDL URL | Target Namespace |
| --- | --- | --- | --- |
| **CustomerService** | `http://localhost:5080/CustomerService.svc` | `http://localhost:5080/CustomerService.svc?wsdl` | `http://bankconnect.example/customer` |
| **AccountService** | `http://localhost:5080/AccountService.svc` | `http://localhost:5080/AccountService.svc?wsdl` | `http://bankconnect.example/account` |
| **TransferService** | `http://localhost:5080/TransferService.svc` | `http://localhost:5080/TransferService.svc?wsdl` | `http://bankconnect.example/transfer` |

---

## 3. How to Import WSDLs into SoapUI

1. Open **SoapUI** (Open Source or ReadyAPI).
2. Click **File -> New SOAP Project** (or press `Ctrl+N`).
3. Enter Project Name: `BankConnect`.
4. Set **Initial WSDL** to:
   ```text
   http://localhost:5080/CustomerService.svc?wsdl
   ```
5. Leave **"Create sample requests for all operations?"** checked and click **OK**.
6. To add the remaining two services to the same SoapUI project:
   - Right-click the `BankConnect` project node in the Navigator tree -> **Add WSDL**.
   - Enter `http://localhost:5080/AccountService.svc?wsdl` and click **OK**.
   - Right-click the `BankConnect` project node again -> **Add WSDL**.
   - Enter `http://localhost:5080/TransferService.svc?wsdl` and click **OK**.

---

## 4. Testing with Pre-Seeded Demo Data (in-memory stubs only)

> The MariaDB schema has **no demo rows**. The IDs below exist only when the API runs with
> `Data__UseInMemoryStubs=true`. Against MariaDB, create a customer with `CreateCustomer` (it now
> requires a `Password` of 8–128 characters) and an account with `OpenAccount` first, then use the
> returned `CustomerId` and `Iban` in the samples (with the token from `Login`).

The in-memory stubs (`AddInMemoryStubs()`) seed ready-to-use records on startup:

- **Demo Customer 1 (Ayse Yilmaz)**:
  - `CustomerId`: `11111111-1111-1111-1111-111111111111`
  - `Email`: `ayse.yilmaz@bankconnect.example`
  - `TRY Account IBAN`: `TR330006100519786457841326` (Balance: `25000.00 TRY`)
  - `USD Account IBAN`: `TR330006100519786457841327` (Balance: `1500.00 USD`)
- **Demo Customer 2 (Mehmet Kaya)**:
  - `CustomerId`: `22222222-2222-2222-2222-222222222222`
  - `Email`: `mehmet.kaya@bankconnect.example`
  - `TRY Account IBAN`: `TR330006100519786457841328` (Balance: `12000.00 TRY`)

The `Login` operation verifies the password against the customer's credential record. Use either
demo email above with the demo password `Demo1234!`. A successful login returns the customer,
`AccessToken`, `TokenType` (`Bearer`), and `ExpiresAtUtc`. `Login` and `CreateCustomer` are
anonymous; every other operation requires an `Authorization` HTTP header with the returned token:

```
Authorization: Bearer <AccessToken from Login>
```

`GetCustomer`, `UpdateCustomer`, and all account/transfer operations also require the token subject
to own the requested customer, IBAN, or transaction; otherwise they return `FORBIDDEN`. A missing or
expired token returns `UNAUTHENTICATED`. In SoapUI, paste the header into the **Headers** tab.
- **Demo Completed Transaction**:
  - `TransactionId`: `cccccccc-1111-1111-1111-111111111111`
  - `IdempotencyKey`: `dddddddd-1111-1111-1111-111111111111`

Copy any request from:
- `docs/customer-service-samples.xml`
- `docs/account-service-samples.xml`
- `docs/transfer-service-samples.xml`
- `docs/fault-samples.xml`

Paste it into the SoapUI request editor and press the green **Run** button.

Optional: Add an HTTP header `X-Correlation-ID` in SoapUI's **Headers** tab at the bottom of the request window to trace a custom correlation ID through logs, response headers, and SOAP Fault `<detail>` elements.

