# BankConnect — Functional Requirements Specification

This document defines the **functional requirements (FRs)** of the **BankConnect – Banking Customer Service Integration** system across all active layers: SOAP 1.1 API (`BankConnect.Api`), EF Core MariaDB Data Layer (`BankConnect.Data`), Azure Service Bus Messaging (`BankConnect.Api/Messaging`), Seeder (`BankConnect.Seeder`), and React SPA (`frontend/`).

---

## 1. System Actors

| Actor | Description | Primary Interface |
| --- | --- | --- |
| **Bank Customer** | End user managing profile, viewing accounts/balances, initiating transfers, and reviewing transaction history. | React SPA (`frontend/`) |
| **External SOAP Client** | Partner banking system, SoapUI, or integration test suite consuming SOAP 1.1 services directly. | `/CustomerService.svc`, `/AccountService.svc`, `/TransferService.svc` |
| **Async Transfer Consumer** | Background hosted service (`TransferConsumer`) reading queued transfer commands and settling balances atomically. | Azure Service Bus Queue (`TransferRequestMessage`) |
| **Operator / Developer** | Runs migrations, seeds demo data, and configures runtime modes (in-memory stubs vs. MariaDB & Service Bus). | `BankConnect.Seeder`, Docker Compose, environment variables |

---

## 2. Customer Management (`CustomerService`)

Endpoint: `/CustomerService.svc` (`http://bankconnect.example/customer`)

| ID | Requirement | Description & Expected Behavior |
| --- | --- | --- |
| **FR-CUS-01** | **Create Customer** (`CreateCustomer`) | The system shall allow registering a new customer with `FirstName`, `LastName`, `Email`, and `PhoneNumber`. It shall assign a new unique `CustomerId` (GUID), set UTC `CreatedAt`/`UpdatedAt` timestamps, reject duplicate emails with `DUPLICATE_REQUEST`, and return the created customer record. |
| **FR-CUS-02** | **Retrieve Customer by ID** (`GetCustomer`) | The system shall allow retrieving a customer profile by `CustomerId` (non-empty GUID). If no matching customer exists, it shall return a `CUSTOMER_NOT_FOUND` SOAP fault. |
| **FR-CUS-03** | **Update Customer Profile** (`UpdateCustomer`) | The system shall allow updating an existing customer's `FirstName`, `LastName`, `Email`, and `PhoneNumber` by `CustomerId`. It shall verify the customer exists (`CUSTOMER_NOT_FOUND`), prevent changing `Email` to an address owned by another customer (`DUPLICATE_REQUEST`), and refresh `UpdatedAt`. |
| **FR-CUS-04** | **Demo Customer Login** (`Login`) | The system shall provide a demonstration-only login operation accepting `Email` and a non-empty `Password`, returning the matching customer record or `CUSTOMER_NOT_FOUND`. *(Note: Passwords are not stored/verified and no auth token is issued; intended solely for demo UI session lookup.)* |

---

## 3. Account Management (`AccountService`)

Endpoint: `/AccountService.svc` (`http://bankconnect.example/account`)

| ID | Requirement | Description & Expected Behavior |
| --- | --- | --- |
| **FR-ACC-01** | **Open Bank Account** (`OpenAccount`) | The system shall allow opening a new `ACTIVE` bank account for an existing `CustomerId` in a supported currency (`TRY`, `USD`, or `EUR`) with an optional `InitialDeposit >= 0`. It shall verify customer existence (`CUSTOMER_NOT_FOUND`), assign a unique `AccountId` (GUID) and a unique 26-character Turkish IBAN (`TR33...`), and return the created account. |
| **FR-ACC-02** | **Inquire Account Balance** (`GetBalance`) | The system shall allow querying current `Balance`, `Currency`, `Status`, and `UpdatedAt` for a given `Iban`. It shall normalize IBAN casing/whitespace and return `ACCOUNT_NOT_FOUND` if the IBAN does not exist. |
| **FR-ACC-03** | **List Accounts by Customer** (`GetAccountsByCustomer`) | The system shall allow retrieving all bank accounts owned by a given `CustomerId`, ordered by creation date ascending. It shall return `CUSTOMER_NOT_FOUND` if the customer does not exist. |

---

## 4. Money Transfers & Asynchronous Settlement (`TransferService` + Messaging)

Endpoint: `/TransferService.svc` (`http://bankconnect.example/transfer`)

| ID | Requirement | Description & Expected Behavior |
| --- | --- | --- |
| **FR-TRN-01** | **Initiate Money Transfer** (`TransferMoney`) | The system shall accept a transfer request with `IdempotencyKey` (non-empty GUID), `FromIban`, `ToIban`, `Amount` (`> 0`), `Currency` (`TRY`/`USD`/`EUR`), and optional `Description`. It shall verify both source and destination accounts exist (`ACCOUNT_NOT_FOUND`), persist a transaction with `Status = PENDING`, **without modifying account balances**, and immediately return `TransactionId`, `Status = PENDING`, and `CreatedAt`. |
| **FR-TRN-02** | **Idempotent Transfer Deduplication** | When `TransferMoney` receives an `IdempotencyKey` that has already been persisted, the system shall return the existing transaction's `TransactionId`, `Status`, and `CreatedAt` instead of creating a duplicate transaction or publishing a duplicate queue message. |
| **FR-TRN-03** | **Publish Transfer Request Event** | Upon persisting a new `PENDING` transaction, the system shall publish a `TransferRequestMessage` (containing `TransactionId`, `IdempotencyKey`, `FromIban`, `ToIban`, `Amount`, `Currency`, `Description`, `CorrelationId`, `CreatedAt`) through `ITransferRequestPublisher` (Azure Service Bus queue in real mode, structured log in stub mode). |
| **FR-TRN-04** | **Asynchronous Transfer Settlement** (`TransferConsumer` & `SettlePendingAsync`) | When real messaging is enabled, the background consumer shall deserialize each `TransferRequestMessage` and settle the `PENDING` transaction atomically:<br>• **Success (`COMPLETED`)**: Debit `FromIban` balance by `Amount`, credit `ToIban` balance by `Amount`, update timestamps, and set `Status = COMPLETED`.<br>• **Business Failure (`FAILED`)**: Leave balances untouched and record `FailureReason` if `Amount <= 0`, `FromIban == ToIban`, either account is missing or not `ACTIVE`, account currency does not match transaction currency, or `FromIban` has insufficient funds.<br>• **Already Settled**: Treat `COMPLETED`/`FAILED` transactions as idempotent no-ops.<br>• **Poison/Unknown Messages**: Dead-letter malformed JSON payloads or unknown `TransactionId` messages; abandon messages on transient errors for retry. |
| **FR-TRN-05** | **Check Transfer Status** (`GetTransferStatus`) | The system shall allow querying the current lifecycle `Status` (`PENDING`, `COMPLETED`, `FAILED`), `FailureReason` (if failed), and `UpdatedAt` by `TransactionId`. |
| **FR-TRN-06** | **Query Transaction History** (`GetTransactionHistory`) | The system shall allow retrieving transactions (ordered by `CreatedAt` descending) filtered by at least one of `CustomerId` (matching any account owned by that customer as sender or receiver) or `Iban`, with optional `FromDate`, `ToDate` (`FromDate <= ToDate`), and `Status` (`PENDING`/`COMPLETED`/`FAILED`) filters. |

---

## 5. Input Validation & Fault Contract Behavior

| ID | Requirement | Description & Expected Behavior |
| --- | --- | --- |
| **FR-VAL-01** | **Request Payload Validation** | Before executing business logic, the API shall validate: non-null requests, non-empty required strings, valid non-empty GUIDs (`CustomerId`, `TransactionId`, `IdempotencyKey`), valid email syntax, valid ISO IBAN structure (15–34 alphanumeric chars starting with 2 letters + 2 digits), distinct `FromIban` and `ToIban`, supported currencies (`TRY`, `USD`, `EUR`), `Amount > 0`, `InitialDeposit >= 0`, valid date range, and valid optional status values. |
| **FR-VAL-02** | **Structured SOAP 1.1 Fault Responses** | Every business or validation error shall return an HTTP 500 SOAP 1.1 `<s:Fault>` containing a typed `<detail><BankFault xmlns="http://bankconnect.example/faults">` with `Code` (`INVALID_AMOUNT`, `ACCOUNT_NOT_FOUND`, `CUSTOMER_NOT_FOUND`, `DUPLICATE_REQUEST`, `VALIDATION_ERROR`, or `INTERNAL_ERROR`), `Message`, and `CorrelationId`. |
| **FR-VAL-03** | **WSDL Service Discovery** | Each SOAP service shall dynamically serve its WSDL definition at `?wsdl` (`/CustomerService.svc?wsdl`, `/AccountService.svc?wsdl`, `/TransferService.svc?wsdl`), including all operations, data contracts, and `BankFault` definitions. |

---

## 6. Web Frontend Application (`frontend/`)

| ID | Requirement | Description & Expected Behavior |
| --- | --- | --- |
| **FR-UI-01** | **Demo Sign-In & Session Guard** | The SPA shall allow users to sign in with an existing customer email and any non-empty password via `CustomerService.Login` (with quick-fill demo accounts for both MariaDB and stub modes) and protect authenticated routes via `RequireSession`. |
| **FR-UI-02** | **Account Dashboard** | The SPA shall display the signed-in customer's accounts, IBANs (with copy-to-clipboard), currencies, statuses, and formatted balances, along with quick navigation to transfers and account opening. |
| **FR-UI-03** | **Open New Account Flow** | The SPA shall allow the customer to open a new account by choosing currency (`TRY`, `USD`, `EUR`) and entering an initial deposit (`>= 0`). |
| **FR-UI-04** | **Money Transfer & Status Tracking Flow** | The SPA shall allow selecting a source account, entering destination IBAN, amount, currency, and description, automatically generating a GUID `IdempotencyKey` per submission, displaying the returned `TransactionId` and `PENDING` status, and polling/refreshing `GetTransferStatus` via `TransferStatusTracker` (including an informational notice when running with stub messaging). |
| **FR-UI-05** | **Transaction History View** | The SPA shall allow filtering the customer's transaction history by account IBAN, date range, and status (`PENDING`, `COMPLETED`, `FAILED`) and displaying failure reasons where applicable. |
| **FR-UI-06** | **Customer Profile Management** | The SPA shall allow the signed-in customer to view and update their first name, last name, email, and phone number via `CustomerService.UpdateCustomer`. |

---

## 7. Operational & Data Seeding Functions

| ID | Requirement | Description & Expected Behavior |
| --- | --- | --- |
| **FR-OPS-01** | **Idempotent Database Migration & Seeding** | `BankConnect.Seeder` shall apply committed EF Core migrations to MariaDB and idempotently seed demo customers (`Ada Lovelace`, `Grace Hopper`), multi-currency accounts (`TRY`, `USD`, `EUR`), and sample `COMPLETED`, `PENDING`, and `FAILED` transactions without duplicating existing rows. After a successful run it shall record a `demo-data-v1` marker in the `SeedHistory` table; subsequent runs apply pending migrations, detect the marker, and exit without repeating the demo lookups. |
| **FR-OPS-02** | **Configurable Stub vs. Real Backends** | The API shall support toggling between real MariaDB (`Data:UseInMemoryStubs=false`) and pre-seeded in-memory data stubs (`Data:UseInMemoryStubs=true`), and between Azure Service Bus (`Messaging:UseInMemoryStubs=false`) and the logging publisher stub (`Messaging:UseInMemoryStubs=true`). It shall reject the invalid combination `Data:UseInMemoryStubs=true` + `Messaging:UseInMemoryStubs=false` at startup. |

---

## 8. Functional Traceability Matrix

| Requirement Group | Primary Code Locations |
| --- | --- |
| `FR-CUS-01..04` | `BankConnect.Api/Services/CustomerService.cs`, `BankConnect.Data/Repositories/CustomerRepository.cs` |
| `FR-ACC-01..03` | `BankConnect.Api/Services/AccountService.cs`, `BankConnect.Data/Repositories/AccountRepository.cs` |
| `FR-TRN-01..06` | `BankConnect.Api/Services/TransferService.cs`, `BankConnect.Data/Repositories/TransactionRepository.cs`, `BankConnect.Api/Messaging/ServiceBusTransferQueue.cs`, `BankConnect.Api/Messaging/TransferConsumer.cs` |
| `FR-VAL-01..03` | `BankConnect.Api/Validation/RequestValidator.cs`, `BankConnect.Api/Faults/BankFaultExceptionTransformer.cs`, `BankConnect.Api/Program.cs` |
| `FR-UI-01..06` | `frontend/src/pages/*`, `frontend/src/api/*`, `frontend/src/auth/*`, `frontend/src/components/*` |
| `FR-OPS-01..02` | `BankConnect.Seeder/Program.cs`, `BankConnect.Api/Program.cs`, `BankConnect.Api/Stubs/*` |
