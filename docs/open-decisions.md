# Open decisions

Deferred choices, each resolved by the first feature that needs it (not batched).
When a feature hits a trigger below, decide it in that feature (ask if unclear),
then remove the row and record the outcome in code/docs.

| Item | Trigger | Current state | Likely when |
|---|---|---|---|
| Currency list in code vs. configuration table | Companies need to enable or configure their own currencies | ISO currencies hardcoded in `Currency` (BAM, EUR, USD, CHF, GBP, RSD) | Phase 3 or never |
| How the operator issues registration keys | Onboarding more than a handful of companies, or the grand administrator (below) | Operator runs `dotnet Erp.Api.dll issue-registration-key [--days N]` on the server; the key is printed once and passed to the company by hand | Before first real customers |
| Grand administrator (operator overview of all companies) | Operator needs to see or support companies, or issue keys from a UI | None. No account can see across companies; there is no list of all companies (`GET /api/companies` was removed) | After MVP |
| Existing account joining another company | A person needs access to two companies (e.g. an accounting office) | Logins are global and emails unique system-wide, but `CreateUser` only creates new accounts; an email in use elsewhere is `User.DuplicateEmail`. Needs a consent/invitation flow so one company can't attach another company's user | After MVP |
| Forgotten password / admin password reset | First user who forgets their password; first email-sending feature | Only `change-password` for the signed-in user exists. A company admin cannot reset a member's password | Phase 1 |
| Electron production origin for CORS | First packaged Electron build used against a real API | In dev, web (`:9000`) and Electron (`:9300`) call `/api` through the Quasar dev-server proxy (same origin); both origins are also in `Cors:AllowedOrigins`. `client-desktop.yml` builds installers that load from `file://`, where a relative `/api` cannot work: the build takes `ERP_API_URL` from the repository variable (unset today, so the installers cannot sign in). Decide the scheme (`file://` or a custom protocol) and add its origin to `Cors:AllowedOrigins` | When the API gets hosted |
| Production hosting of the web client | API gets hosted | `client-web.yml` deploys the SPA to GitHub Pages (`https://<owner>.github.io/<repo>/`, hash routes). With no hosted API the page loads but sign-in fails. Web builds call `/api` on their own origin unless `ERP_API_URL` is set; Pages cannot proxy, so the API will be cross-site: the origin goes into `Cors:AllowedOrigins`, and the refresh cookie's `SameSite=Strict` (sent only same-site) must be revisited, or the SPA moves to a host that serves the API under the same site | When the API gets hosted |
| Staging branch and environment | API gets hosted | One branch (`main`); every push to `main` deploys the SPA to Pages, and nothing deploys the API. Likely: a `staging` GitHub environment (own `ERP_API_URL`, secrets and approval rule) fed from `main`, production from tags or a `release` branch, and the seeder run against staging only | When the API gets hosted |
| Code signing of desktop installers | First installer given to a customer | `client-desktop.yml` uploads unsigned installers as workflow artifacts (Windows NSIS, macOS DMG x64/arm64, Linux AppImage); SmartScreen and Gatekeeper warn, and macOS may refuse to open the app without notarization. Needs a Windows code-signing certificate and an Apple Developer ID (secrets in the repo), and a decision on publishing tags as GitHub Releases and on auto-update | Before first real customers |
| Auth rate limit counts refreshes | An office with several users behind one public IP, or users with many tabs | `identity-auth` (10 requests/min per IP) covers login, refresh and registration. Each tab start or reload is one refresh, so a busy office can hit 429; the client then treats the session as lost and shows the login page. Options: separate (higher) limit for refresh, per-user partition for refresh | Before first real customers |
| Logout in other tabs | Users report staying signed in in another tab | Logout revokes the refresh token, but other open tabs keep their in-memory access token until it expires (≤ 15 min) or they refresh. Could broadcast logout (BroadcastChannel) | When it matters |
| Client IP behind a reverse proxy | First deployment behind a proxy or load balancer | Login rate limiting partitions by `RemoteIpAddress`; behind a proxy all clients share one partition until forwarded headers are configured | First deployment |
| Outbox with more than one API instance | Running two or more API instances | `OutboxProcessor` assumes one instance; two would both deliver a message (handlers are idempotent, but work doubles). Needs row locking (`FOR UPDATE SKIP LOCKED`) or a single dispatcher | Scaling out |
| Purchasing and sales in foreign currency | A supplier invoices, or a customer is invoiced, in EUR etc. | Purchase orders, receipts, supplier invoices and all sales documents are KM only; stock unit costs are KM. Needs exchange rates (configuration, effective-dated) and a rule for which rate values the receipt or the invoice | When a foreign partner is needed |
| Back-dated stock documents and cost | Users confirm documents dated in the past, or Finance needs period-exact costs | The weighted average follows the order of confirmation, not the document date; a back-dated receipt does not revalue issues confirmed earlier. Options: forbid dates before the last confirmed movement, or recalculate | Phase 3 |
| Storno price differences | Finance posts stock documents | A storno of a receipt takes the goods out at their original value as far as the stock value allows; any rest (stock would be left negative or with value but no quantity) is reported as `PriceDifference` on the event line. Finance decides the account (price differences / COGS) | Phase 3 |
| Reserved stock | Confirmed sales orders should hold stock, or customers are promised goods another order takes | Not implemented: available = on hand; a confirmed sales order reserves nothing. A delivery note checks stock only when it is confirmed (FR-WH-03: it stays a draft and shows the shortages) | When overselling becomes a problem |
| LOT expiry rules | Expired goods must not be issued, or issues should pick the earliest expiry (FEFO) | LOTs carry an optional expiry date set by their first receipt; issues name the LOT and nothing checks expiry | When needed |
| Stock counts (FR-WH-05) | FR-WH-05 is scheduled | Not implemented; a count would post its differences as receipts and issues | Later phase |
| Warehouse data for articles created before the module | A database that existed before Warehouse is upgraded instead of reseeded | Warehouse learns about articles only from Core's `ArticleCreated`/`ArticleUpdated` events; older articles are unknown to it until they are edited. Dev databases are reseeded with `--reset`; a real upgrade would need Core to republish its articles | First real upgrade |
| Purchase price tolerance | Invoices often differ from the order price | A supplier invoice may charge any price; the difference per line is reported as `PriceDifference` (see Resolved). No tolerance and no approval step for large differences | Phase 3 |
| Service purchases | Buying services (transport, maintenance) or other non-stock costs | Order lines must be goods; an invoice needs confirmed receipt lines (FR-PUR-02). Needs order lines without receipts, or invoices without an order | Phase 3 |
| Supplier-stated PDV differs from the computed PDV | A supplier's printed PDV differs by rounding | The invoice's PDV is computed (per line, rounded to fening); the supplier's own figure is not recorded. Options: record it and accept differences up to a few fening | Phase 3 |
| Non-deductible input PDV | Purchases whose input PDV cannot be deducted (e.g. representation) | All input PDV on supplier invoices is treated alike; Finance would need a deductible/non-deductible flag per VAT code or line | Phase 3 |
| Receipts left "Confirming" | The API stops between the warehouse call and completing a receipt | The receipt stays Confirming (its quantity counts as pending) until someone confirms it again; the UI says so and offers to finish. There is no automatic retry | When it happens in practice |
| Customer credit limits | Customers who must not be sold to beyond a limit or with overdue invoices | None: orders and invoices are never blocked. Needs a limit per customer (Core or Sales) and open receivables from Finance (FR-FIN-03) | Phase 3 |
| Sales discounts | Line or document discounts (rabat) on offers, orders and invoices | None: the price on the line is what is charged; an agreed reduction after the fact is a value-reduction credit note. Needs a discount % per line (and maybe per document) carried into invoices and events | When customers ask |
| Price lists and default sale prices | Users should not type every price | No sale price on articles and no price lists: each offer or order line is priced by hand (KM, without PDV). Options: a sale price per article (Core), or effective-dated price lists per customer group (Sales) | When customers ask |
| PDV exemptions and reverse charge | Exports, deliveries to free zones, or reverse-charge supplies | Companies define 0 % VAT codes (e.g. OSL) and pick them per line; nothing checks that a 0 % code fits the customer or the supply, and the invoice prints no legal basis for the exemption | Before the first export invoice |
| Offer expiry | Sent offers past their validity are still accepted | `ValidUntil` is printed but not enforced; an expired offer can still be accepted (FR-SAL-02). Options: refuse, warn, or a job that marks offers expired | When it matters |
| Closing a partly delivered sales order | A customer cancels the rest of an order | A storno is only possible while nothing was delivered or invoiced; the rest of a partly delivered order stays open for ever. Needs a "close remaining" action that sets the open quantity to zero (and an event for reporting) | When it happens in practice |
| Sales documents left "Confirming" | The API stops between the warehouse call and completing a delivery note or a credit note with returns | Same as goods receipts: the document stays Confirming (its quantities count as pending) until someone confirms it again; the UI says so and offers to finish. No automatic retry | When it happens in practice |
| Returns that do not match an invoice | Goods come back that were never invoiced, or from another customer | A return is always a credit note on an invoice line (at the invoice price, back at the delivery cost). Goods returned before invoicing are handled by reversing the delivery note | When it happens in practice |
| Stock events of documents other modules own | Finance posts from events | Warehouse publishes StockReceived / StockIssued / StockTransferred for every stock document, also those Purchasing and Sales create through the command contract, which their own events (GoodsReceived, GoodsDelivered, CreditNoteIssued) already cover; the stock events do not say which module owns the document (the document has SourceModule). Options: add SourceModule to the stock events, or Finance skips stock documents named in a module event | Phase 3 |
| Payments and trial balance in the simulated year | Finance module | The simulator (`tools/Erp.Seeder/Simulation`) has no payments or postings, so FR-GEN-03 is only In progress. Add an `ISimulationActivity` for payments, facts for them in `TradingTally`, and a trial balance check in `SimulationChecks` | Phase 3 |

## Resolved

- **Article groups** (Core module, FR-MD-05): a flat list per company (code, name, active), no hierarchy; every article is in
  exactly one group. Groups are never deleted: an inactive group keeps its articles but takes no new ones. Changing groups needs
  `core.article-groups.manage`; listing them needs only `core.articles.read`, because the article form offers them. The migration
  put existing articles into a default group per company (`OSTALO`). `ArticleCreated` and `ArticleUpdated` carry the group's id
  (null only in events from before this change); no module keeps it yet, and the migration published no events, so a module that
  starts to needs a backfill, and group events if it wants names. `expected-answers.json` has the gross margin per group and the
  simulator's self-checks compare it with the database. Margins use an article's current group: moving an article moves its history.
- **Simulated year** (seeder stage 2, FR-GEN-01/02): `simulate` creates its own company from the stage 1 master data, opened
  on 1 January of the year, because the stage 1 sample orders are dated 2026 and stock is valued in the order of confirmation.
  Modules already read the time only from `IClock`, so the seeder registers a simulated one and no `TimeProvider` was added.
  "Same seed, same data" covers business data, document numbers and `expected-answers.json`, not ids (`Guid.CreateVersion7`).
  An article is on a document at most once: lines are posted in the order they are loaded, which would otherwise change the
  average cost by a rounding. `PDV17` rises to 18 % on 1 July; that rate is fictional.
- **Requirements aligned with the code** (thesis Chapter 3 diagrams): actors now include the Platform operator, who
  issues registration keys, and FR-ACC-05 (register a company only with a valid key) records what Identity already
  does. Roles stay company-defined; requirements.md names the seeder's roles for each actor. NFR-SEC-03 takes the
  configured values (access token 15 minutes, refresh token 14 days). FR-PUR-02 now says supplier invoices are linked
  to confirmed goods receipts, as the code requires; buying services stays open under "Service purchases". Statuses
  were set to Implemented only where passing tests cover the requirement.
- **Sales documents** (Sales module, FR-SAL-01…05): offers (Draft → Sent → Accepted/Rejected; numbered when sent, frozen afterwards; no storno, as they post nothing); an accepted offer becomes one draft sales order with its lines (deleting that draft undoes the acceptance); sales orders, delivery notes, invoices and credit notes go Draft → Confirmed, numbered on confirmation and immutable afterwards, corrected by storno or credit notes. Each invoice and each delivery note belongs to one order; each credit note to one invoice.
- **Invoicing services** (Sales module): goods are invoiced from confirmed delivery lines, up to delivered − invoiced; services are invoiced straight from their order lines, up to ordered − invoiced, without a delivery note. One invoice can mix both. Prices and VAT codes come from the order line.
- **Credit notes** (Sales module, FR-SAL-05, NFR-INT-01): an invoice is reversed in full by a storno only while no credit note was made on it; otherwise it is corrected by credit notes. Each credit note line refers to an invoice line and either returns goods (at the invoice price; back into a chosen warehouse at the delivery's cost per unit, through the Warehouse receipt command) or only reduces the value. A line never takes more than is left: net amount − credited, quantity − returned (pending credit notes included). PDV is computed at the rates of the invoice's date, since the credit note corrects that invoice. Returned goods do not reopen the order.
- **Delivery and cost of goods sold** (Sales module): confirming a delivery note issues stock through `IStockDocumentCommands.IssueAsync` (idempotent per delivery note, key "sales" + note id), in the same Confirming steps as goods receipts. On Stock.Insufficient the note is a draft again and the API returns 409 with the shortages (FR-WH-03). The issue's line values (weighted average) are the cost of goods sold, stored on the note and published in `GoodsDelivered`; `CreditNoteIssued` carries what returns came back at. A delivery note is reversed (stock comes back at the same cost) only while none of it is invoiced.
- **Warehouse issue command** (Sales module): `IStockDocumentCommands` gained `IssueAsync`; `ReverseAsync` also reverses an issue made by a command. Same rules as `ReceiveAsync` (command log, same key + same payload returns the first result, failures leave nothing behind).
- **Number series per module** (Sales module): Warehouse, Purchasing and Sales each own their `number_series` and counters (same shape, small duplicated code); a shared building block was not worth refactoring two finished modules for. Sales numbers offers when they are sent and the other documents when they are confirmed.
- **Permission codes in the client** (Sales module): Erp.Api publishes every module's permission codes as the OpenAPI enum schema `PermissionCode` (with `x-enumNames`, e.g. `SalesOffersRead`); orval generates it, and `client/src/router/permissions.ts` builds its per-module groups from the generated values, so a renamed or removed permission fails the client's type check.
- **PDV rate lookup errors** (Sales module): `IVatCalculator` reports missing rates as `VatRateNotFoundError` with the codes and the keys of every line that uses them; Purchasing and Sales map the keys to their lines instead of matching the message text.
- **Warehouse command contract** (Purchasing module): `IStockDocumentCommands` in `Erp.Modules.Warehouse.Contracts` (`ReceiveAsync`, `ReverseAsync`), idempotent per source document through `warehouse.command_log` (same key and payload: the first result; same key, other payload: 409 `Command.IdempotencyKeyReused`; failures leave nothing behind). No transaction spans the two modules: Purchasing freezes a receipt as Confirming, calls Warehouse, then completes it; a repeated confirmation repeats the call and gets the same stock document. A stock document created this way is reversed only by its owning module.
- **Price differences** (Purchasing module): stock is valued at the order price when goods are received. A supplier invoice at another price does not revalue stock (the goods may already be issued at the weighted average); each invoice line records `PriceDifference` = net − received value, and `SupplierInvoiceRegistered` carries it for Finance's price-difference account.
- **PDV rates and calculation** (Purchasing module, for Sales too): rates are company configuration in `core.vat_rates` (company-defined codes, effective-dated, never edited); articles have an optional default VAT code. `IVatCalculator` (Core.Contracts) is implemented in Erp.Localization.BiH: PDV per line = net × rate rounded to fening, totals per rate are sums of lines, rates for the document date.
- **Over-receipt and over-invoicing** (Purchasing module): not allowed. A receipt line may take at most what is open on the order line (ordered − received − pending in receipts being confirmed); an invoice line at most what is received and not invoiced. The order is the lock that serializes both.
- **Synchronous commands between modules** (approved after the Warehouse module): a module may expose queries and commands as
  interfaces in its .Contracts project when the caller needs the answer at once, e.g. a stock issue that must be able to fail
  with `Stock.Insufficient` before Sales confirms its delivery note. Commands are idempotent (key: source module + source
  document id); everything else stays event-based. Events only were rejected: an issue could fail after the user was told the
  delivery note is confirmed, which needs a compensating saga. Modules still reference only other modules' .Contracts projects,
  checked in compiled assemblies (`ModuleBoundaryTests`) and in project files (`ProjectReferenceTests`).
- **Business date** (Warehouse module): `IClock.Today` is the date in the business time zone. The host builds
  `SystemClock` with `BiHLocale.TimeZone` (Europe/Sarajevo, in Erp.Localization.BiH). Stock documents may not be dated
  after it; a storno is dated with it.
- **Client test runner** (Warehouse client pages): Vitest (`npm run test`, `client/vitest.config.ts`), for client
  logic that needs no browser (stock document form rules, the auth interceptor); run in `client-web.yml`. Pages are still
  checked by lint and type check only.
- **Article tracking type** (Warehouse module): none / LOT / serial, set in Core when the article is created and fixed
  afterwards (Core cannot see stock); a service is never tracked. Warehouse keeps its own copy of articles from Core's events.
- **Stock document numbering** (Warehouse module): a number is assigned on confirmation, gapless, counted per company,
  document type and year of the document date; prefix and padding come from the effective-dated `warehouse.number_series`
  table (no defaults in code). Confirming without a series fails with `NumberSeries.NotConfigured`.
- **Concurrent stock movements** (Warehouse module, FR-WH-03): confirm, storno and draft edits lock the document, then
  the stock items, serial numbers and number counter they touch (`SELECT … FOR UPDATE`, fixed order), in one transaction;
  check constraints keep quantities and values non-negative as a last line of defence.
- **Error kinds** (Core module; extended by Identity): `Error.Type` is `Failure | Validation | NotFound | Conflict | Unauthorized`,
  mapped to HTTP 422 / 400 / 404 / 409 / 401. `ValidationError` carries error codes per property; clients turn codes into UI text.
- **EF Core construction** (Core module): `Entity` / `AggregateRoot` have a protected parameterless
  constructor for materialization; entities add a private one. Properties use private setters.
- **Users and tenants** (Identity module): a user is a global login; a `Membership` (with CompanyId) gives roles in one company.
  Users, refresh tokens and registration keys are platform-level and have no CompanyId. Each company's data is fully separate.
- **Roles and permissions** (Identity module): each module declares permission codes in its Contracts (e.g. `CorePermissions`);
  companies build roles from them; a built-in, read-only Administrator role per company grants all. Permissions are checked
  against the database on every request, so changes apply immediately; the access token carries only the user id.
- **Company registration** (Identity + Core): the operator issues a single-use, expiring registration key. Step 1
  `POST /api/registration` redeems it and creates the administrator's account; step 2 `POST /api/companies` creates the
  company; Core's `CompanyCreated` event (outbox) makes that user the company's administrator. Passwords never travel in events.
- **Seeder references** (seeder stage 1): `Erp.Seeder` keeps its Core reference and adds Identity and Erp.Localization.BiH;
  it composes the modules like Erp.Api and creates everything through their Application commands. Mock data comes from
  Bogus with a fixed seed. Seeded users have no default password: it is passed with `--password` (or `ERP_SEED_PASSWORD`).
  It writes only to local databases; `--reset` drops all module schemas first, and only in `erp_dev` or `erp_test_*` databases.
- **Concurrent refresh from several browser tabs** (client shell): the client refreshes single-flight within a tab
  (one shared promise) and across tabs (Web Locks, lock `erp-session-refresh`), so a tab only refreshes after another
  tab's rotation has updated the cookie. No server-side reuse grace period.
- **Keep or remove `coverlet.collector`** (CI setup): removed. CI (`.github/workflows/backend.yml`) builds and tests
  but does not measure coverage, and nothing else collected it. Add it back (`tests/Directory.Build.props`) together
  with a coverage step if coverage becomes a goal.
- **Integration tests** (Identity feature): `Erp.Integration.Tests` is kept; it hosts the API with `WebApplicationFactory`
  on a Testcontainers PostgreSQL (`pgvector/pgvector:pg17`), so `dotnet test` needs Docker running.
