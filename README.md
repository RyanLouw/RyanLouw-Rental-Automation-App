# Rental Automation App V2

Clean rewrite of the application, with the existing PostgreSQL schema as the compatibility baseline.
**Development foundation only — do not deploy to the live server.** The original application remains on main.

## Run locally with Aspire

Prerequisites: .NET 10 SDK, Docker Desktop (or a working Docker-compatible container runtime), and trusted local HTTPS development certificate.

```sh
dotnet dev-certs https --trust
dotnet run --project RLRentalApp.AppHost
```

The Aspire dashboard starts:
- PostgreSQL container with a persistent development volume.
- A dedicated database named `rentaldb_v2_demo` (connection resource `rentaldb`).
- A one-shot schema and demo data bootstrap (idempotent, guarded against non-demo DB names).
- The web app, only after database initialisation succeeds.

Open the **web** endpoint in the Aspire dashboard. Home is at `/`, Administration at `/Admin`, and the historical ledger at `/Admin/Ledger`. After updating an existing demo, sign out and back in to refresh the administrator role. Login: `demo@rental.local` / `DemoRental!2027`.
These credentials are synthetic and only available within the development demo. No production database connection,
email credentials or actual tenant information is needed. Demo records use the month of first boot; choose that month for statement previews.
To restart with fresh demo data, explicitly remove the local Aspire PostgreSQL volume via your container runtime (this removes only that demo database; confirm the exact volume first).

## Projects

- Web: thin MVC controllers and views, document renderer, configuration and dependency composition.
- Core: models, DTOs, interfaces, focused managers, business-rule services. No EF or database entity dependencies.
- DataAccess: EF Core mappings of legacy rental tables, DTO projections, transactional audited changes and ASP.NET Identity.
- Migrations: demo-only baseline and seed; no destructive migration scripts.
- AppHost / ServiceDefaults: local orchestration, health and telemetry.
- Tests: statement and daily-interest business rules.

## Implemented in the current V2 build

- Separate monthly Home dashboard and role-protected Administration area. Select a lease and processing month, capture payments/services/other entries, review and download a statement.
- Admin property and tenant create/edit/archive/restore, lease creation/end/renewal and effective-dated rent rates, plus before/after administration audit history. Archived records retain their historical contracts and ledger. New leases begin with a lease-specific zero opening balance.
- Full editable ledger by lease with tenant name, dates, transaction IDs, types, descriptions, references, amounts and running balances. Add payments, services, rent and other corrections in one save. Soft deletion, immutable original capture records, concurrency checks and before/after audit history.
- Monthly draft statement: carry forward previous posted rent, display the processing month's non-rent entries and preview next month's rent only if appropriate for the lease.
- Download a clearly labelled draft PDF using the original V1 JPEG logo, header, contact details and style.
- Daily simple-interest preview split at actual payment dates through month-end; round total once. Billing defaults are read from a dedicated V2 demo settings table (4th, 23%, R200).
- Local Identity login and Aspire-provisioned demo data.
- CI build/unit-test workflow and a PostgreSQL demo smoke test (bootstrap twice, login, ledger, statement and PDF), with no production deployment. The smoke test does not start the Aspire dashboard itself.

## PDF import and tax workflow

The Home dashboard contains independent Payments, Services, Rent, Tax expenses and Other fees popups.
Select the property/lease and processing month first. Payment and service uploads are scoped to the selected property and contract;
tax imports are scoped to the property only, and can also be opened via the Tax records page for vacant or archived properties.
PDF text extraction (including a password field for encrypted PDFs) suggests rows for manual confirmation. Unknown payment references remain visible;
debit-marked bank rows are excluded and unmarked rows require verification. No extracted row is automatically posted. Service and owner expense suggestions are separate.
The original PDF bytes, extracted text and candidate rows are stored in the **demo** database using additive columns on the existing source_file table.
Only checked rows are posted, atomically with their audit and source links. Re-importing the same PDF row is blocked; overlapping but different PDFs can
still contain duplicate transactions, so the review flags matching dates/amounts for checking. Tax entries remain in the existing property_tax_entry
table (expenses negative, income/credits positive) and never affect a tenant statement. Download a date-filtered tax ledger PDF.
Rent defaults from the agreement for the following month and is only posted on explicit approval. Already-posted rent is guarded against repeat posting.
The line-based extraction is an initial parser, not a tested bank/vendor-specific template. Scanned PDFs require OCR (not yet implemented);
real anonymized statements are needed to verify layouts and add configurable template rules. Google Drive/external storage is not connected in the V2 demo.

## Critical safety and compatibility notes

- The existing database **is not modified**. Both bootstrap and V2 web are deliberately restricted to the named local demo database and Development environment.
- Additive V2 audit and soft-delete columns are applied only in the demo database. The original source payment/service/rent-rate records are retained unchanged; statement_sdt is the authoritative corrected V2 ledger. Historical rent corrections therefore do not overwrite rental agreements. Production migration and reconciliation must account for this. Selected legacy SQL schema scripts are reused only to create the demo schema. Test/demo data reset scripts were excluded. Existing production migration history must not be replayed.
- The demo reads and edits legacy `statement_sdt` as the ledger and `tenant.current_amount_outstanding` as the historic opening balance, as V1 did. Reconcile those balances against real issued statements (including tenants with multiple leases) before production rollout.
- The displayed statement is a preview: projected rent is **not** posted, and PDFs are drafts. Interest is quoted only, never posted or included silently in the PDF. No emails are sent.
- The interest preview uses the posted net balance on the configurable due day (initially the 4th), excluding future postings, and positive payments after the 4th. Fee eligibility, prior periods/credits, interest-on-interest policy, and audit-backed posting must be settled before enabling charges. 365-day simple interest is inherited from V1.
- No production deployment workflow is included in this branch. A planned production migration, rollback, .NET runtime upgrade, authorisation and reconciliation are required before merging/deploying.
- Confirm QuestPDF licence eligibility before commercial production use.

## Next milestones

1. Verify PDF extraction with real anonymized bank, municipality and body corporate documents, and final production migration checks.
2. Durable draft/issued statements and monthly rent posting; preserve issued copies.
3. Cross-document duplicate reconciliation and multiple saved payment-reference aliases.
4. Configurable PDF extraction templates and provider/property overrides.
5. Settings editor, late-fee and interest policies and approved ledger posting with audit and non-duplicating accrual.
6. Configurable central sender, email logs, test send, retry and manual approval; Google Drive.
7. Expanded tax report summaries and exports, user/role management UI and full production compatibility testing.
