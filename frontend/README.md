# BankConnect Frontend

React + Vite + TypeScript single-page client for the BankConnect SOAP 1.1 API. In development it
calls the API directly at `http://localhost:5080` with no Vite proxy. In the Docker stack the SPA is
compiled into `BankConnect.Api` and served from the same origin, so no separate frontend server
runs there.

## Prerequisites

- Node.js 20+ (the repo was developed with Node 26).
- The API running in stub mode:

```bash
# from the repository root
Data__UseInMemoryStubs=true dotnet run --project BankConnect.Api
```

## Run

```bash
cd frontend
npm install
npm run dev
```

Open `http://localhost:5173`. The Vite server uses `strictPort: true`, so it fails instead of
silently moving to another port that the API CORS allowlist does not recognize.

## Scripts

```bash
npm run dev        # Vite dev server on http://localhost:5173
npm run typecheck  # TypeScript project build check
npm run test       # Vitest unit tests
npm run build      # Typecheck plus production bundle in dist/
npm run preview    # Preview the production bundle
npm run lint       # Oxlint
```

## Configuration

`VITE_SOAP_BASE_URL` overrides the API base URL (default `http://localhost:5080`). Copy
`.env.example` to `.env.local` if you need a different host or port.

The API must allow the frontend origin. `http://localhost:5173` is already in
`BankConnect.Api/appsettings.json` under `Cors:AllowedOrigins`; running the UI on another
host/port requires updating that allowlist.

## Stub login and demo data

`Login` is a demonstration-only stub: it looks a customer up by email and accepts **any non-empty
password**. Credentials are not verified or stored and no token is issued.

The demo list in the UI covers both data modes:

- MariaDB seeder (`docker compose up --build`, or `BankConnect.Seeder`): `ada.lovelace@example.com`
  and `grace.hopper@example.com`.
- In-memory stubs (`Data__UseInMemoryStubs=true`): `ayse.yilmaz@bankconnect.example` and
  `mehmet.kaya@bankconnect.example`.

In stub mode transfers stay `PENDING` because the background settlement consumer is disabled. The
UI displays this caveat on the transfer status tracker. The Docker stack uses the logging messaging
stub too, so transfers stay `PENDING` there as well.
