-- One-off correction for the matching December 2026 legacy backup.
-- Only run by the guarded local UpgradeTest runner AFTER its normal legacy checks.
-- The three aggregate fingerprints identify the captured records without putting
-- tenant details, property names, source descriptions or financial amounts in Git.
-- Entry dates are checked separately (old OR corrected) to support safe retries.
-- No financial amounts, payments, source records or existing audit rows are changed.
DO $reconciliation$
DECLARE
    property_hash text;
    ledger_hash text;
    owner_hash text;
    ledger_changed integer;
    owner_changed integer;
BEGIN
    LOCK TABLE property, statement_sdt, property_tax_entry IN SHARE ROW EXCLUSIVE MODE;

    SELECT encode(sha256(convert_to(string_agg(
        concat_ws('|', id, name, to_char(created_at, 'YYYY-MM-DD HH24:MI:SS.US')),
        E'\n' ORDER BY id), 'UTF8')), 'hex')
    INTO property_hash
    FROM property WHERE id IN (1,2,3,4);
    IF property_hash IS DISTINCT FROM '93031f87cd8effe8c27d5851f863ce8cc20d0e4b5e7971428526351c6275339e' THEN
        RAISE NOTICE 'January 2027 reconciliation: unrelated property data; no correction applied.';
        RETURN;
    END IF;

    CREATE TEMP TABLE v2_jan2027_ledger_dates (
        id bigint PRIMARY KEY, old_date date NOT NULL, new_date date NOT NULL
    ) ON COMMIT DROP;
    INSERT INTO v2_jan2027_ledger_dates VALUES
        (161, DATE '2026-11-01', DATE '2026-12-01'),
        (175, DATE '2026-12-01', DATE '2027-01-01'),
        (150, DATE '2026-12-01', DATE '2026-11-01'),
        (151, DATE '2026-12-01', DATE '2026-11-01');

    CREATE TEMP TABLE v2_jan2027_owner_dates (
        id bigint PRIMARY KEY, old_date date NOT NULL, new_date date NOT NULL
    ) ON COMMIT DROP;
    INSERT INTO v2_jan2027_owner_dates
    SELECT id, DATE '2026-12-01', DATE '2026-11-01'
    FROM (SELECT generate_series(79,92) AS id UNION ALL SELECT generate_series(98,103)) ids;

    SELECT encode(sha256(convert_to(string_agg(
        concat_ws('|', s.id, s.property_id, s.tenant_id, s.lease_id, s.entry_type,
            s.description, s.source_table, s.source_id, s.amount::text,
            to_char(s.created_at, 'YYYY-MM-DD HH24:MI:SS.US')),
        E'\n' ORDER BY s.id), 'UTF8')), 'hex')
    INTO ledger_hash
    FROM statement_sdt s JOIN v2_jan2027_ledger_dates f ON f.id=s.id;

    SELECT encode(sha256(convert_to(string_agg(
        concat_ws('|', t.id, t.property_id, t.description, t.entry_type, t.amount::text,
            coalesce(t.source_file_id::text,''), to_char(t.created_at, 'YYYY-MM-DD HH24:MI:SS.US')),
        E'\n' ORDER BY t.id), 'UTF8')), 'hex')
    INTO owner_hash
    FROM property_tax_entry t JOIN v2_jan2027_owner_dates f ON f.id=t.id;

    IF ledger_hash IS DISTINCT FROM 'a4c5dadf4fedef6ecb265c70e733475e5e158e0a712a6962b91f14d13ba7243a'
        OR owner_hash IS DISTINCT FROM '92557b0f079ed44e6b2501300399748dce41177c98086c1963df4da160a84642'
        OR EXISTS (
            SELECT 1 FROM statement_sdt s JOIN v2_jan2027_ledger_dates f ON f.id=s.id
            WHERE s.v2_deleted_at IS NOT NULL OR s.entry_date NOT IN (f.old_date,f.new_date)
        )
        OR EXISTS (
            SELECT 1 FROM property_tax_entry t JOIN v2_jan2027_owner_dates f ON f.id=t.id
            WHERE t.entry_date NOT IN (f.old_date,f.new_date)
        )
    THEN
        RAISE EXCEPTION 'January 2027 reconciliation: expected legacy records differ. No changes applied. Review the ledger and owner entries before retrying.';
    END IF;

    -- Validate final rental months, including rows that will move out of a month.
    IF EXISTS (
        SELECT 1 FROM v2_jan2027_ledger_dates f
        JOIN statement_sdt corrected ON corrected.id=f.id AND corrected.entry_type='Rent'
        JOIN statement_sdt other ON other.lease_id=corrected.lease_id AND other.entry_type='Rent'
            AND other.v2_deleted_at IS NULL AND other.id <> corrected.id
        LEFT JOIN v2_jan2027_ledger_dates moving ON moving.id=other.id
        WHERE date_trunc('month',coalesce(moving.new_date,other.entry_date))::date=f.new_date
    ) THEN
        RAISE EXCEPTION 'January 2027 reconciliation: a correction would create duplicate rent. No changes applied.';
    END IF;

    WITH before AS MATERIALIZED (
        SELECT s.id,to_jsonb(s) AS snapshot
        FROM statement_sdt s JOIN v2_jan2027_ledger_dates f ON f.id=s.id
        WHERE s.entry_date<>f.new_date
    ), changed AS (
        UPDATE statement_sdt s
        SET entry_date=f.new_date, updated_at=current_timestamp AT TIME ZONE 'UTC',
            v2_version=s.v2_version+1
        FROM v2_jan2027_ledger_dates f
        WHERE s.id=f.id AND s.entry_date<>f.new_date
        RETURNING s.id,s.lease_id,to_jsonb(s) AS snapshot
    )
    INSERT INTO v2_ledger_audit(lease_id,ledger_entry_id,action,actor_id,actor_name,changed_at,reason,before_json,after_json)
    SELECT c.lease_id,c.id,'Update','migration:jan2027','Local data migration',
        current_timestamp,'January 2027 reconciliation: date corrected using month-end capture history.',
        b.snapshot,c.snapshot
    FROM changed c JOIN before b ON b.id=c.id;
    GET DIAGNOSTICS ledger_changed = ROW_COUNT;

    WITH before AS MATERIALIZED (
        SELECT t.id,to_jsonb(t) AS snapshot
        FROM property_tax_entry t JOIN v2_jan2027_owner_dates f ON f.id=t.id
        WHERE t.entry_date<>f.new_date
    ), changed AS (
        UPDATE property_tax_entry t
        SET entry_date=f.new_date,updated_at=current_timestamp AT TIME ZONE 'UTC'
        FROM v2_jan2027_owner_dates f
        WHERE t.id=f.id AND t.entry_date<>f.new_date
        RETURNING t.id,t.property_id,to_jsonb(t) AS snapshot
    )
    INSERT INTO v2_admin_audit(entity_type,entity_id,action,actor_id,actor_name,changed_at,reason,before_json,after_json)
    SELECT 'PropertyTax',c.property_id,'Update','migration:jan2027','Local data migration',
        current_timestamp,'Correct November 2026 owner expense batch captured on 1 December.',
        b.snapshot,c.snapshot
    FROM changed c JOIN before b ON b.id=c.id;
    GET DIAGNOSTICS owner_changed = ROW_COUNT;

    RAISE NOTICE 'January 2027 reconciliation: corrected % ledger and % owner dates.', ledger_changed, owner_changed;
END
$reconciliation$;
