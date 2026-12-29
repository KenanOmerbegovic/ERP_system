# ERP

Modular monolith ERP for Bosnia and Herzegovina: Erp.Api (.NET 10, PostgreSQL) and a Quasar client
in [client/](client/README.md) for web and desktop.

## Local setup

Prerequisites: .NET 10 SDK, Docker, Node.js (for the client).

1. Start the database: `docker compose up -d` (PostgreSQL on localhost:5433).
2. One-time: give the API a JWT signing key in [user secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets)
   (stored in your user profile, never in the repository):

   PowerShell:

   ```powershell
   $bytes = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
   dotnet user-secrets set "Identity:Jwt:SigningKey" ([Convert]::ToBase64String($bytes)) --project src/Erp.Api
   ```

   Bash:

   ```bash
   dotnet user-secrets set "Identity:Jwt:SigningKey" "$(openssl rand -base64 48)" --project src/Erp.Api
   ```

   The API refuses to start if the key is missing, shorter than 32 bytes, or a known placeholder.
   Changing the key signs everyone out.
3. Run the API: `dotnet run --project src/Erp.Api` (http://localhost:5094; migrates the database in Development).
4. Mock data: `dotnet run --project tools/Erp.Seeder -- --size small --password <password>`,
   or set `ERP_SEED_PASSWORD` and leave `--password` out (also for `simulate` below).
   It also creates warehouses, number series and opening stock (confirmed receipts dated 2026-01-01), VAT rates,
   purchase orders with goods receipts and supplier invoices, and sales: offers, orders, delivery notes, invoices,
   credit notes and an invoice storno.
   A database seeded before the Warehouse module existed needs `--reset`: Warehouse learns about articles only
   from Core's `ArticleCreated` events, so older articles are unknown to it. `--reset` deletes all data, so it only runs
   on the local database `erp_dev` or a throwaway one named `erp_test_*`.

   A whole year of trading instead:
   `dotnet run --project tools/Erp.Seeder -- simulate --year 2025 --seed 42 --scale small --password <password> [--reset]`.
   It creates its own company, trades day by day through the modules' commands, checks the result, and writes the
   correct answers to typical questions (revenue, top customers, stock, margins) to
   `artifacts/seed/expected-answers.json` (not committed). The same year, seed and scale give the same business data
   and the same file; only the ids differ. The rise of the PDV rate to 18 % on 1 July is fictional.
5. Client: see [client/README.md](client/README.md).

Outside Development there are no user secrets: set `Identity__Jwt__SigningKey` from the host's secret store.

## Tests

`dotnet test` (needs Docker running; integration, seeder, Warehouse, Purchasing and Sales tests use Testcontainers. Warehouse tests
need real PostgreSQL because confirming documents relies on row locks and check constraints).
