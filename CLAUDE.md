# ERP — instructions for Claude Code

## What this is
Modular monolith ERP in C# / .NET 10. The client app in /client (see Client) talks to
Erp.Api over HTTPS. PostgreSQL, EF Core, one DbContext and schema per module.
Target market: Bosnia and Herzegovina. UI language: Bosnian. Code: English.

## Architecture rules (enforced by Erp.Architecture.Tests — never weaken them)
- Modules reference other modules only via their .Contracts project, never their implementation project.
- Cross-module communication is event-based (integration events through the outbox), with one exception:
  a module may expose synchronous queries and commands as interfaces in its .Contracts project, implemented
  inside the module, when the caller needs the answer at once — e.g. a stock issue that must be able to fail
  with Stock.Insufficient before the caller confirms its own document.
  - Such commands must be idempotent: they take an idempotency key (source module + source document id),
    and a repeated call returns the first result instead of acting twice.
  - Everything else (notifications, reactions to what another module did) stays event-based.
- Inside a module: Endpoints -> Application -> Domain. Domain depends only on SharedKernel.
  Infrastructure (EF Core DbContext, mappings) implements Application interfaces; Application never depends on Infrastructure.
- Country rules live only in Erp.Localization.BiH behind module-defined interfaces.
- No hardcoded rates, accounts, or numbering. Use configuration tables (effective-dated).

## Client
One Quasar (Vue 3 + TypeScript) app in /client, built for web (SPA) and
desktop (Electron). Same code for both targets. Mobile (Capacitor) may be
added later — do not add it or mobile-specific code now.
- Platform-specific code only in client/src/platform/ behind one interface.
- API client generated from Erp.Api's OpenAPI spec; never hand-write DTOs.
- Tokens: access token in memory; refresh token in platform secure storage. Never localStorage.
- Electron: contextIsolation on, nodeIntegration off.
- All layouts responsive.

## Domain rules
- Documents: Draft -> Confirmed. Confirmed documents are immutable; correct via storno.
- Money: use the Money type, decimal only, explicit rounding. Default currency KM (BAM).
- Every entity has CompanyId. Only exception: platform-level identity records in the Identity
  module (users, refresh tokens, registration keys); users reach company data through a Membership.
- Posting rules for each document type are described in docs/posting-rules.md.

## Data
- Mock data comes only from tools/Erp.Seeder, via Application commands.
- Never add test or demo data inside src/. Never special-case mock data.
- After changing posting or stock logic, run the seeder self-checks.

## Conventions
- Feature folders: Modules/X/Application/Invoices/CreateInvoice.cs (command + handler + validator).
- FluentValidation for input, Result<T> for expected failures, exceptions only for bugs.
- Async all the way, CancellationToken on every public async method.
- Tests: every new command gets unit tests; posting and tax logic gets example-based tests.

## Workflow
- Work on one feature per session. Read the module's existing code before adding to it.
- Before finishing: dotnet build (zero warnings), dotnet test, then the seeder (--size small).
- If a domain rule is unclear, ask instead of guessing.
- Before starting a feature, check docs/open-decisions.md for items it triggers; resolve them in that feature.


## Local environment
- Database: `docker compose up -d` starts PostgreSQL (pgvector image) on localhost:5433
  (not 5432: a native Windows PostgreSQL service uses that port on this machine).
- Dev connection string: Host=localhost;Port=5433;Database=erp_dev;Username=erp;Password=erp_dev_password
- Dev credentials are for local use only; never use them outside Development.
- JWT signing key: never in appsettings or the repo. Locally it is in dotnet user-secrets (one-time setup in README.md);
  the API refuses to start without a real key. Tests generate their own random key.
- First company: `dotnet run --project src/Erp.Api -- issue-registration-key` prints a key; register with it
  (`POST /api/registration`, then `POST /api/companies`). See src/Erp.Api/Erp.Api.http.
- `dotnet test` needs Docker running (Erp.Integration.Tests and Erp.Seeder.Tests use Testcontainers).
- Simulated year: `dotnet run --project tools/Erp.Seeder -- simulate --year 2025 --seed 42 --scale small|full --password <password> [--reset]`
  trades a year through Application commands on a simulated `IClock`, runs its self-checks and writes artifacts/seed/expected-answers.json.
  Its tally and checks (tools/Erp.Seeder/Simulation) restate the business rules on purpose; never compute them from the database or a module.
- Seeder: `dotnet run --project tools/Erp.Seeder -- --size small|full --password <password> [--reset]`
  (or set ERP_SEED_PASSWORD, also for simulate). It prints the seeded logins; a second run needs --reset, which wipes all module
  schemas and only runs on local databases named erp_dev or erp_test_* (name throwaway and test-container databases that way).
- Client: start the API with `dotnet run --project src/Erp.Api` (http://localhost:5094), then in /client
  `npm run dev` (web, :9000) or `npm run dev:electron` (desktop, :9300). The dev server proxies /api to the API.
- After changing an endpoint or contract: `dotnet build` (rewrites openapi/Erp.Api.json), then in /client
  `npm run api:generate`. Generated code is in client/src/api/generated; never edit it.
- Client checks: `npm run lint:check` and `npm run typecheck` in /client.
- CI (.github/workflows): backend.yml (build with warnings as errors, test, OpenAPI document committed up to date),
  client-web.yml (generated client up to date, lint, type check, SPA build; deploys to GitHub Pages from main),
  client-desktop.yml (installers for Windows/macOS/Linux on v* tags or manual run). Commit openapi/Erp.Api.json
  and client/src/api/generated together with the endpoint change, or CI fails.
  - Requirements live in docs/requirements.md. Reference their IDs in branch names, commits, PRs and test names, and update their Status when implemented.