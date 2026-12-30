# Rental Automation App V2

Clean rewrite of the application, with the existing PostgreSQL schema as the compatibility baseline.
**Development foundation only — do not deploy to the live server.** The original application remains on main.

## Run locally with Aspire

Prerequisites: .NET 10 SDK, Docker Desktop (or a working Docker-compatible container runtime), and a trusted local HTTPS development certificate.

### Default: rehearse the V1-to-V2 upgrade with a local backup

1. Make a full PostgreSQL **Custom** format backup in DBeaver, containing schema and data for the entire rental database. Keep a secure copy outside the repository.
2. Place the local file at `RLRentalApp.Migrations/Sql/LocalBackup/dump-postgres-202612291801.backup`, or set a different absolute path using `RentalDemo__BackupPath`.
3. Install PostgreSQL client tools (including `pg_restore`, compatible with both the local PostgreSQL server and the `pg_dump` version used for the export; preferably use the same major version for all three). The runner searches PATH and standard Windows/DBeaver client directories. If needed, specify the exact executable.

PowerShell (optional overrides; use your own paths):

```powershell
$env:RentalDemo__BackupPath = "C:\Backups\dump-postgres-202612291801.backup"
$env:RentalDemo__PgRestorePath = "C:\Program Files\PostgreSQL\17\bin\pg_restore.exe"
```

```sh
dotnet dev-certs https --trust
dotnet run --project RLRentalApp.AppHost
```

Aspire provisions a persistent local PostgreSQL container and a **dedicated database `rentaldb_v2_test`**. The migration process:
- Only restores if that database is completely empty. Validates all required legacy tables and their data sections in the archive first.
- Restores schema and data in a single transaction, without dropping anything, and without restoring the original roles/privileges.
- Does not run the V1 baseline or synthetic seed on restored data. Applies the ordered additive V2 SQL scripts, then the explicitly guarded January 2027 date reconciliation in UpgradeTest mode. Records their checksums in `v2_schema_migration` and skips already applied scripts.
- Checks original rows/columns in 11 rental tables before and after the upgrade, rolling back if any original rows differ during the additive schema migrations. The one-off reconciliation runs only after that verification, in the same transaction.
- Creates the local Identity administrator and starts the web app only after successful migration. External Google Drive uploads are disabled in this mode. Email sending is not implemented.
- On subsequent starts, skips the backup restore even if the file is no longer present. An incomplete backup fails visibly instead of falling back to demo data.

Open the **web** endpoint in Aspire. Login: `demo@rental.local` / `DemoRental!2027`. These credentials are for local testing only. Do not expose the test instance publicly; it may contain real tenant information. A local copy is not a production deployment.

**Never commit a real rental backup.** The backup directory and extensions are ignored for new files, but an already tracked backup must be removed from Git separately after safely preserving your local copy. Removing a file from the branch does not remove its contents from previous Git history. Do not run the migration against the live server.

### Optional: use synthetic demo data instead

PowerShell:

```powershell
$env:RentalDemo__Mode = "Demo"
dotnet run --project RLRentalApp.AppHost
```

Set `RentalDemo__Mode` back to `UpgradeTest` to return to the restored database. Demo uses a separate `rentaldb_v2_demo` database; its synthetic data and existing edits are retained. Do not delete the shared PostgreSQL volume to reset one mode because both databases are stored there.

## Projects

- Web: thin MVC controllers and views, document renderer, configuration and dependency composition.
- Core: models, DTOs, interfaces, focused managers, business-rule services. No EF or database entity dependencies.
- DataAccess: EF Core mappings of legacy rental tables, DTO projections, transactional audited changes and ASP.NET Identity.
- Migrations: local backup restoration and tracked additive upgrades; baseline and seed for synthetic demo mode only.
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

- The existing database **is not modified**. Both bootstrap and V2 web are restricted to the two named local databases and Development environment.
- Additive V2 audit and soft-delete columns are applied only in the selected local test or demo database. The original source payment/service/rent-rate records are retained unchanged; statement_sdt is the authoritative corrected V2 ledger. Historical rent corrections therefore do not overwrite rental agreements. Production migration and reconciliation must account for this. Selected legacy SQL schema scripts are reused only to create the demo schema. Test/demo data reset scripts were excluded. Existing production migration history must not be replayed.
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

### Central Google Drive document archive

In the demo, open **Administration → Document storage**. No Google login or
credentials are required to run it. Confirmed bank and supplier PDF imports
retain their original bytes in PostgreSQL and create a local archive entry in
the same database transaction. The same supplier PDF reviewed for services
and tax in the same property/month is archived once. Archive draft statements
and generated tax reports with the explicit Archive buttons; downloading a
preview alone does not upload it.

To enable an optional Google Drive test connection:

1. In Google Cloud, enable the Google Drive API, configure the OAuth consent
   screen, and create a **Web application** OAuth client. Register the exact
   callback URI `http://localhost:5178/Admin/Integrations/GoogleCallback` (or the
   HTTPS URL of the actual application). Add the central Google account as a
   test user if applicable.
2. On your development machine, from the solution directory, configure user
   secrets (never commit these values):
   ```bash
   dotnet user-secrets set --project RLRentalApp.Web "GoogleDrive:ClientId" "YOUR_CLIENT_ID"
   dotnet user-secrets set --project RLRentalApp.Web "GoogleDrive:ClientSecret" "YOUR_CLIENT_SECRET"
   dotnet user-secrets set --project RLRentalApp.Web "GoogleDrive:RedirectUri" "http://localhost:5178/Admin/Integrations/GoogleCallback"
   dotnet user-secrets set --project RLRentalApp.Web "GoogleDrive:AllowExternalUploads" "true"
   ```
3. Restart the application and use **Connect Google Drive**. Authorize the
   central account (separate from the application's Identity login). The app
   requests offline access and the limited `drive.file` scope, creates/reuses
   an app-owned folder with the chosen name, and stores an encrypted refresh
   token. It does not request full access to existing Drive folders.
4. New confirmed originals are queued automatically. Files go under
   `Root / Property (ID) / YYYY / MM / Category`. Existing local archive
   entries can be queued individually using **Upload to Drive**. Failed jobs
   retry with backoff (five attempts); after that, select **Retry**. A job is
   bound to its original account and root so reconnecting to a different
   account cannot redirect pending documents. PDF originals are never deleted.
   An upload already underway may finish during a disconnect.

The worker reserves a Drive-generated ID in the database before attempting a
PDF upload, so a lost response can be retried against the same ID. Google
OAuth testing-mode refresh tokens may expire; reconnect when needed.
Disconnect removes the locally stored credential, but does not revoke Google's
grant or delete existing Drive files. Revoke access in the Google account
if required. For a future production release, configure a durable,
access-controlled ASP.NET Core Data Protection key ring and secret store,
HTTPS callback and appropriate OAuth consent publishing. A stored token
cannot be decrypted if its protection keys are lost.

This is still the guarded Aspire/demo build, not a production migration.
Documents confirmed before this feature have their existing original files
preserved but are not automatically backfilled or transferred. Live Drive
authorization/upload requires the operator's Google Cloud credentials and
explicit consent. Supplier template editing and the unified service/tax
review remain separate work.

### Supplier PDF rules and combined review

Open **Administration → Supplier PDF rules**, select a property, and create
separate templates for the municipality, body corporate or another supplier.
New templates begin with one blank tenant-charge rule. Add owner expenses separately, or use the common-rules starter if desired.
Each template is a versioned list of ordered rules. Rules support literal
alternatives separated by `|` or safe non-backtracking regular expressions,
a canonical ledger description, tenant/owner charge or credit, first/last
or nth monetary value, and an expected-charge check. New or edited rules use an explicit destination instead of automatically converting credit markers. A negative/credit-marked charge is left unselected for review. Previously saved rules keep their existing behavior until edited.
Per-rule validation supports an optional minimum/maximum monthly total and
a percentage deviation from the average of comparable recorded months over
a configurable 0–12-month lookback. New rules start at 0 (off); fixed limits work immediately. A one-month lookback compares the previous month, longer lookbacks require at least two recorded months. Missing
months are not assumed to be zero. The current month's recorded amounts and
selected new rows are added for the proposed total. History uses the same
property, canonical description and entry type across its contracts.

Use **Test extraction and checks** with a sample PDF or copied extracted text
before saving a template. Testing does not post or archive anything. When
processing statements, use the **Services & tax PDF** popup and choose the
supplier template. Both tenant and owner charges can be reviewed in the
same dialog, corrected, deselected or added manually; unclassified lines are
not selected by default. Check amounts after editing and explicitly approve
any validation warnings. Confirming saves both ledgers and one original PDF
archive atomically. Previously imported source lines are not posted again,
even if imported through the old separate paths. Tax-only imports also work
for vacant properties. If the billing month has multiple possible contracts,
select the correct contract on the monthly dashboard before importing tenant
charges. Template changes apply to future uploads; in-progress reviews retain
a snapshot of their rules. Scanned/image-only PDFs still require OCR or manual
capture, and line-based extraction is not a guarantee that every charge was
found. Confirm against the actual supplier document.

#### Multi-month body corporate statements

For the dated `Date / Source / Description / Debit / Credit / Cumulative`
invoice layout, the app detects invoice rows, chooses the newest invoice
month by default, and excludes other months, carried-forward balances,
payments, footers, meter continuation lines and running totals. Select an
explicit **Invoice month on PDF** to process an older month's invoices.
The **Rental posting month** is independent (for example a January invoice
may be captured with December services). The review shows both months.

Only configured charges appear in the matched results. Plain-text rules
match the normalized invoice charge name exactly (e.g. Levies does not match
CSOS Levies; Water does not match Communal water). Billing month suffixes
and meter-period annotations are removed from the charge name. The actual
Debit or Credit column is read automatically, overriding the generic amount
position for this recognized layout. Other genuine invoice charges are
listed separately in the template test; use **Tenant** or **Owner** to add
a draft rule without importing data. Add-rule buttons also work without
JavaScript. The layout is recognized conservatively; ambiguous rows need
manual review.

Newly recognized invoice lines use a stable invoice-date / invoice-number /
line-number key scoped to the property, preventing repeated posting even
when the invoice appears on another statement PDF. Previously posted
line-key rows from the exact same original PDF are also recognized; older
imports from different files cannot be guaranteed to match the new key.

### Learn supplier rules from multiple PDFs

From **Administration → Supplier PDF rules → Set up from supplier PDFs**, or the monthly dashboard / owner tax records, select 1–5 PDFs together (10 MB each). No supplier statement is required for a property. In the single review, each PDF gets its own supplier selection, optional invoice month, extracted charges, amount-column selector, and Tenant / Owner expense / Ignore classification. Use **Remember classifications** and **Save templates only** for setup without financial entries. For monthly posting, use **Save charges and selected templates**. The whole posting and template update is transactional. When a known supplier type is unambiguous, the app suggests its active template automatically; otherwise choose the correct one and apply it. Ignore classifications are remembered; unknown lines require explicit review. Owner expenses are records for tax preparation, not determinations of deductibility. Source PDF text and original files remain available. Generic supplier discovery is heuristic and requires review; scans without readable text still need OCR/manual capture. Advanced templates remain available for irregular formats and optional validation thresholds.

### Monthly processing checklist

The dashboard has an admin-only monthly checklist and property overview. Each property has one owner-expense review, plus a separate workflow for each applicable rental contract (including an incoming contract for next month). A property with no contract can process owner expenses alone. Recorded transactions show evidence rather than automatically implying reconciliation; next month's properly posted rent is detected automatically. Review/skip/reopen decisions are scoped to property, contract where applicable, and month, and audited. Skips/reopens require reasons. Relevant ledger, supplier template or billing changes invalidate earlier review confirmations; statement and manual external-email confirmation also depend on prior tenant steps. Mark rent not applicable to suppress an unposted rent projection on dashboard-linked previews for that month. A checklist confirmation does not itself post, send, freeze or archive a PDF. Email confirmation is explicitly manual until a delivery integration exists. The additive `V2MonthlyChecklist.sql` script is applied by the Aspire demo bootstrap without altering existing financial tables.

## Historical rent reconciliation

The monthly dashboard checks every tracked property month through the selected processing month, including historical contracts. The default tracking start is the property's original `created_at` month; Administrators can override it on Properties with an audited reason. No historical charge is posted, deleted or altered by the checker.

Rent is checked per active contract (including partial months), with one rent posting on the first of the month or first contractual day, the effective rent rate, and no duplicate charges. A zero configured rate requires no posting. Missing months, unexpected amounts, suspicious dates, and conflicting rates are visible; resolve errors in the historical ledger/contract settings. Confirm a genuine vacancy, waiver or agreed amount difference with an audited reason. An explicit prior monthly rent waiver also carries into history while the underlying evidence remains unchanged. These are review decisions, not automatic financial credits; post any actual credit separately. Exceptions are invalidated when relevant rent evidence changes.

The statement-review and external-email-confirmation checklist actions remain blocked until the property history is resolved. Drafts can still be viewed/downloaded. Existing next-month rent is detected and protected from repeat posting, but now needs confirmation to count in monthly progress. The outgoing contract remains available through the following processing month for final services; only the active incoming contract is expected to receive future rent. Check partial-month amounts and allocate delayed supplier bills to the appropriate contracts manually.


### January 2027 local backup reconciliation

`V2January2027Reconciliation.sql` is a one-time, versioned **local UpgradeTest** data migration, not a production migration. It also runs when restarting an already restored local database that has not applied it. The January statement is prepared in the **December 2026** processing month: rent is due next month, while services and owner expenses belong to the processing month.

The script only recognises the specific legacy property/transaction snapshot through aggregate SHA-256 fingerprints. Unrelated backup data is left alone, mismatched target records or duplicate rental months abort the transaction, and already corrected dates do not create duplicate audit entries. It corrects two rent dates, two service dates and twenty owner-expense dates; it records before/after details in V2 audit history without changing amounts, payments or the original source records. The uncertain older rent history and rebate signs are deliberately not changed. No private backup or tenant details are included in the migration. Select December 2026 on the monthly dashboard after starting Aspire.
