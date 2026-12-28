# V2 agreed requirements

- Preserve production PostgreSQL data and existing migration history. Develop against an isolated Aspire demo database.
- One-page/flow monthly processing: import and reconcile payments, review municipal/body corporate costs and optional late charges, prepare statements, download first, manually send.
- Payments: partial payments, multiple aliases per tenant, unknown references reviewed and optionally remembered; duplicate protection based on import identity rather than amount alone.
- Municipal/body corporate PDF parsing: editable templates with search text/regex, extraction rules, test results and property/provider overrides. Manual correction before committing.
- Statement: tenant name; date, description, amount, running balance; previous balance carried forward; processing month's services/payments and upcoming month's Rent. Rent depends on lease dates, with manual override; final services can still be charged after move-out.
- Interest: after 4th, daily simple annual interest (initial 23%), split by payment dates, through last calendar day or full settlement. Show full calculation and optional approval. Do not send automatically.
- Late payment fee configurable (initial R200), optional approval; included in manually sent notice when applicable. Once-per-period policy and which charges accrue interest still need confirmation.
- Admin ledger: full tenant history with transaction IDs, add/edit/delete multiple rows, save atomically, retain filters and position, complete immutable audit (who/when/reason/before/after), preserve issued statement history.
- Email: configurable sender/provider, no secrets in repo, test connectivity, useful errors, retry/logging; diagnose V1 local-versus-server failures separately.
- Architecture: thin controller -> focused manager -> data access interface; reusable services; Core Models (VM/DTO/enum/request/response); entities in DataAccess. Never expose entities through controllers.
