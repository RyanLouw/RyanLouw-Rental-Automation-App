-- Demo-only additive changes. Preserve existing source_file and property_tax_entry rows.
ALTER TABLE source_file ADD COLUMN IF NOT EXISTS v2_content bytea;
ALTER TABLE source_file ADD COLUMN IF NOT EXISTS v2_property_id integer REFERENCES property(id);
ALTER TABLE source_file ADD COLUMN IF NOT EXISTS v2_lease_id integer REFERENCES lease(id);
ALTER TABLE source_file ADD COLUMN IF NOT EXISTS v2_month date;
ALTER TABLE source_file ADD COLUMN IF NOT EXISTS v2_actor_id text;
ALTER TABLE source_file ADD COLUMN IF NOT EXISTS v2_candidates jsonb;
ALTER TABLE statement_sdt ADD COLUMN IF NOT EXISTS v2_source_file_id bigint REFERENCES source_file(id);
CREATE TABLE IF NOT EXISTS v2_import_posting (
    id bigserial PRIMARY KEY,
    source_file_id bigint NOT NULL REFERENCES source_file(id),
    file_hash varchar(100) NOT NULL,
    kind varchar(50) NOT NULL,
    scope_id integer NOT NULL,
    row_key varchar(100) NOT NULL,
    ledger_entry_id bigint REFERENCES statement_sdt(id),
    tax_entry_id bigint REFERENCES property_tax_entry(id),
    CONSTRAINT ux_v2_import_posting UNIQUE(file_hash,kind,scope_id,row_key)
);
