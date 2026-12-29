-- Additive: no changes to existing ledger, tax or archived PDF data.
CREATE TABLE IF NOT EXISTS v2_supplier_template (
    "Id" serial PRIMARY KEY,
    "PropertyId" integer NOT NULL REFERENCES property(id),
    "Name" varchar(100) NOT NULL,
    "SupplierType" varchar(30) NOT NULL,
    "Active" boolean NOT NULL DEFAULT true,
    "Version" integer NOT NULL DEFAULT 0,
    "RulesJson" jsonb NOT NULL DEFAULT '[]'::jsonb
);
CREATE INDEX IF NOT EXISTS ix_v2_supplier_template_property ON v2_supplier_template("PropertyId");
ALTER TABLE source_file ADD COLUMN IF NOT EXISTS v2_supplier_snapshot jsonb;
ALTER TABLE source_file ADD COLUMN IF NOT EXISTS v2_supplier_notices jsonb;
