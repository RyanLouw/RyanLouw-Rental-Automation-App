-- Additive only; existing rows and legacy source records are retained.
ALTER TABLE statement_sdt ADD COLUMN IF NOT EXISTS v2_deleted_at timestamptz;
ALTER TABLE statement_sdt ADD COLUMN IF NOT EXISTS v2_version integer NOT NULL DEFAULT 0;
ALTER TABLE statement_sdt ADD COLUMN IF NOT EXISTS v2_reference varchar(200);
CREATE TABLE IF NOT EXISTS v2_ledger_audit (
    id bigserial PRIMARY KEY,
    lease_id integer NOT NULL REFERENCES lease(id),
    ledger_entry_id bigint NOT NULL REFERENCES statement_sdt(id),
    action varchar(10) NOT NULL CHECK (action IN ('Add','Update','Delete')),
    actor_id text NOT NULL,
    actor_name text NOT NULL,
    changed_at timestamptz NOT NULL,
    reason varchar(500) NOT NULL,
    before_json jsonb,
    after_json jsonb
);
CREATE INDEX IF NOT EXISTS ix_v2_ledger_audit_lease ON v2_ledger_audit(lease_id, changed_at DESC, id DESC);
