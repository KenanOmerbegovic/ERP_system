# Diagrams (thesis Chapter 3)

UML diagrams of the ERP, drawn from the code with [PlantUML](https://plantuml.com). One `.puml` file per figure.
The figures have no titles; captions are in the thesis. The rendered images in `png/` and `svg/` are generated from
these files and are never edited by hand.

| File | Figure | Page |
| --- | --- | --- |
| `fig-3-01-components.puml` | Modules, Contracts and allowed dependencies | landscape |
| `fig-3-02-use-cases-access.puml` | Use cases: access and master data | portrait |
| `fig-3-03-use-cases-documents.puml` | Use cases: sales, purchasing and warehouse documents | portrait |
| `fig-3-04-use-cases-planned.puml` | Use cases: planned | portrait |
| `fig-3-05-activity-sales-order.puml` | Sales: offer to confirmed order | portrait |
| `fig-3-06-activity-sales-delivery.puml` | Sales: delivery note (insufficient-stock branch) | landscape |
| `fig-3-07-activity-sales-invoicing.puml` | Sales: invoice and credit note | portrait |
| `fig-3-08-activity-purchasing-receipt.puml` | Purchasing: order and goods receipt | landscape |
| `fig-3-09-activity-purchasing-invoice.puml` | Purchasing: supplier invoice | portrait |
| `fig-3-10-activity-purchasing-storno.puml` | Purchasing: receipt storno (insufficient-stock branch) | landscape |
| `fig-3-11-state-document-lifecycle.puml` | Document lifecycle (Draft, Confirming, Confirmed, storno) | portrait |
| `fig-3-12-state-offer-lifecycle.puml` | Offer lifecycle | portrait |
| `fig-3-13-class-core.puml` | Core module: main classes | portrait |
| `fig-3-14-class-warehouse.puml` | Warehouse module: main classes | portrait |
| `fig-3-15-class-purchasing.puml` | Purchasing module: main classes | portrait |
| `fig-3-16-class-sales.puml` | Sales module: main classes | landscape |
| `fig-3-17-seq-login.puml` | Login | portrait |
| `fig-3-18-seq-refresh-logout.puml` | Session refresh and logout | portrait |
| `fig-3-19-seq-confirm-delivery-note.puml` | Confirming a delivery note | portrait |
| `fig-3-20-seq-ai-assistant-planned.puml` | AI assistant question flow (planned) | portrait |
| `fig-3-21-er-overview.puml` | Schemas and links between them | landscape |
| `fig-3-22-er-identity.puml` | ER: identity | portrait |
| `fig-3-23-er-core.puml` | ER: core | portrait |
| `fig-3-24-er-warehouse.puml` | ER: warehouse | portrait |
| `fig-3-25-er-purchasing-orders.puml` | ER: purchasing, orders and receipts | landscape |
| `fig-3-26-er-purchasing-invoices.puml` | ER: purchasing, supplier invoices | portrait |
| `fig-3-27-er-sales-orders.puml` | ER: sales, offers, orders and deliveries | landscape |
| `fig-3-28-er-sales-invoices.puml` | ER: sales, invoices and credit notes | portrait |
| `fig-3-29-er-shared-tables.puml` | ER: tables every module schema has | portrait |

## Rendering

Docker must be running. The scripts use the `plantuml/plantuml` image, so nothing else (Java, Graphviz) is needed.

```powershell
./scripts/render-diagrams.ps1      # Windows PowerShell
```

```bash
scripts/render-diagrams.sh         # Linux, macOS, Git Bash
```

Both scripts render every `fig-*.puml` to `docs/diagrams/png/` and `docs/diagrams/svg/`. They delete those two
folders first, so a figure that was renamed or removed does not linger. Set `PLANTUML_IMAGE` to pin an image version,
e.g. `PLANTUML_IMAGE=plantuml/plantuml:1.2026.10`. Use the SVG files in the thesis where the word processor supports
them; otherwise use the PNG files.

To render a single file while editing:

```bash
docker run --rm -v "$PWD/docs/diagrams:/data" plantuml/plantuml -charset UTF-8 -tpng -o /data/png /data/fig-3-11-state-document-lifecycle.puml
```

## Fitting A4

Each figure is sized so that, scaled to fit its page, the 11 px base text is at least 6 pt. The "Page" column says
which page it needs:

- portrait: text area 16 × 22 cm, so at most about 830 × 1140 px
- landscape: text area 24.7 × 14 cm, so at most about 1280 × 730 px

When a figure grows past that, split it rather than shrink it.

## Style

All figures include `_style.iuml`: black, white and grey, plus one accent colour (`$ACCENT`, dark blue) for the
elements a figure is about: `.Contracts` projects, synchronous commands, integration events, aggregate roots and the
`Stock.Insufficient` branch. Elements that are planned but not implemented carry the stereotype `«planned»` and are
drawn grey and dashed.

## Keeping them true

The diagrams use real class, role, permission, endpoint and table names. When the code changes, update the figure in
the same pull request and re-render. The per-schema ER figures (3.22–3.28) list every column of the EF Core model
snapshots (`src/Modules/*/Infrastructure/Migrations/*Snapshot.cs`) with its type, nullability and foreign keys; only
`company_id` is left out where it is not a foreign key. Main sources:

- Modules and references: `src/Modules/*/*.csproj`, `tests/Erp.Architecture.Tests`
- Domain classes: `src/Modules/*/Domain`
- Permissions per endpoint: `src/Modules/*/Endpoints`, `*Permissions.cs` in each `.Contracts` project; seeded roles in
  `tools/Erp.Seeder/Data/SeedDataGenerator.cs`
- Flows: `Application/Deliveries/DeliveryConfirmation.cs` (Sales), `Application/Receipts/ReceiptConfirmation.cs`
  (Purchasing), `Application/Commands/StockDocumentCommands.cs` (Warehouse), `Application/Auth` (Identity),
  `client/src/stores/auth.ts`
- Actors and requirement IDs: `docs/requirements.md`
