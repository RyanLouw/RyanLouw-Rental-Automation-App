-- Additive, demo only. No production migration is applied.
ALTER TABLE property ADD COLUMN IF NOT EXISTS v2_version integer NOT NULL DEFAULT 0;
ALTER TABLE tenant ADD COLUMN IF NOT EXISTS v2_version integer NOT NULL DEFAULT 0;
ALTER TABLE lease ADD COLUMN IF NOT EXISTS v2_version integer NOT NULL DEFAULT 0;
-- Existing leases retain the legacy tenant-level opening balance. New contracts have their own starting balance.
ALTER TABLE lease ADD COLUMN IF NOT EXISTS v2_opening_outstanding numeric(12,2);
CREATE TABLE IF NOT EXISTS v2_admin_audit (
    id bigserial PRIMARY KEY,
    entity_type varchar(30) NOT NULL,
    entity_id integer NOT NULL,
    action varchar(30) NOT NULL,
    actor_id text NOT NULL,
    actor_name text NOT NULL,
    changed_at timestamptz NOT NULL,
    reason varchar(500) NOT NULL,
    before_json jsonb,
    after_json jsonb
);
CREATE INDEX IF NOT EXISTS ix_v2_admin_audit_time ON v2_admin_audit(changed_at DESC,id DESC);
