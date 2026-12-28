-- Existing V1 schema: 0001.sql
-- ============================
-- 0001.sql - Initial Schema
-- ============================
-- This migration can run against older development databases that already
-- contain some of the base tables but do not have FluentMigrator version rows.
-- Keep the DDL idempotent so the runner can baseline those databases instead
-- of failing with "relation already exists".

-- ============================
-- Property
-- ============================
CREATE TABLE IF NOT EXISTS property (
    id              SERIAL PRIMARY KEY,
    name            VARCHAR(200) NOT NULL,
    address_line1   VARCHAR(300),
    address_line2   VARCHAR(300),
    notes           TEXT,
    is_active       BOOLEAN NOT NULL DEFAULT TRUE,
    created_at      TIMESTAMP NOT NULL DEFAULT NOW()
);

-- ============================
-- Tenant
-- ============================
CREATE TABLE IF NOT EXISTS tenant (
    id          SERIAL PRIMARY KEY,
    full_name   VARCHAR(200) NOT NULL,
    email       VARCHAR(200),
    phone       VARCHAR(50),
    notes       TEXT,
    is_active   BOOLEAN NOT NULL DEFAULT TRUE,
    created_at  TIMESTAMP NOT NULL DEFAULT NOW()
);

-- ============================
-- Lease (Tenant occupancy)
-- ============================
CREATE TABLE IF NOT EXISTS lease (
    id              SERIAL PRIMARY KEY,
    property_id     INTEGER NOT NULL REFERENCES property(id) ON DELETE CASCADE,
    tenant_id       INTEGER NOT NULL REFERENCES tenant(id) ON DELETE CASCADE,
    start_date      DATE NOT NULL,
    end_date        DATE,
    notes           TEXT,
    created_at      TIMESTAMP NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS ix_lease_property ON lease(property_id);
CREATE INDEX IF NOT EXISTS ix_lease_tenant ON lease(tenant_id);

-- ============================
-- RentRate (rent changes over time)
-- ============================
CREATE TABLE IF NOT EXISTS rent_rate (
    id              SERIAL PRIMARY KEY,
    lease_id        INTEGER NOT NULL REFERENCES lease(id) ON DELETE CASCADE,
    effective_from  DATE NOT NULL,
    amount          NUMERIC(12,2) NOT NULL,
    notes           TEXT
);

CREATE INDEX IF NOT EXISTS ix_rent_rate_lease ON rent_rate(lease_id);

-- ============================
-- ServiceType (Lookup)
-- ============================
CREATE TABLE IF NOT EXISTS service_type (
    id          SERIAL PRIMARY KEY,
    name        VARCHAR(100) NOT NULL,
    is_utility  BOOLEAN NOT NULL DEFAULT TRUE
);

-- Seed service types without duplicating them if this script is baselining an
-- existing database that was created before migrations were version-tracked.
INSERT INTO service_type (name, is_utility)
SELECT seed.name, seed.is_utility
FROM (
    VALUES
        ('Water', TRUE),
        ('Electricity', TRUE),
        ('Sanitation', TRUE),
        ('Refuse', TRUE),
        ('Body Corporate', FALSE),
        ('Other', FALSE)
) AS seed(name, is_utility)
WHERE NOT EXISTS (
    SELECT 1
    FROM service_type st
    WHERE LOWER(st.name) = LOWER(seed.name)
);

-- ============================
-- SourceFile (Uploaded documents)
-- ============================
CREATE TABLE IF NOT EXISTS source_file (
    id              BIGSERIAL PRIMARY KEY,
    file_name       VARCHAR(300) NOT NULL,
    content_type    VARCHAR(100),
    storage_path    VARCHAR(500),
    file_hash       VARCHAR(100),
    file_kind       VARCHAR(50),
    parse_status    VARCHAR(50) DEFAULT 'Pending',
    parsed_text     TEXT,
    parse_error     TEXT,
    uploaded_on     TIMESTAMP NOT NULL DEFAULT NOW()
);

-- ============================
-- ServiceCharge
-- ============================
CREATE TABLE IF NOT EXISTS service_charge (
    id              BIGSERIAL PRIMARY KEY,
    lease_id        INTEGER NOT NULL REFERENCES lease(id) ON DELETE CASCADE,
    service_type_id INTEGER NOT NULL REFERENCES service_type(id),
    billing_period  DATE NOT NULL, -- first day of month
    amount          NUMERIC(12,2) NOT NULL,
    source_file_id  BIGINT REFERENCES source_file(id),
    notes           TEXT
);

CREATE INDEX IF NOT EXISTS ix_service_charge_lease ON service_charge(lease_id);
CREATE INDEX IF NOT EXISTS ix_service_charge_period ON service_charge(billing_period);

-- ============================
-- Payment
-- ============================
CREATE TABLE IF NOT EXISTS payment (
    id                  BIGSERIAL PRIMARY KEY,
    lease_id            INTEGER NOT NULL REFERENCES lease(id) ON DELETE CASCADE,
    paid_on             DATE NOT NULL,
    amount              NUMERIC(12,2) NOT NULL,
    payer_name          VARCHAR(200),
    reference           VARCHAR(200),
    matched_to_period   DATE,
    source_file_id      BIGINT REFERENCES source_file(id),
    notes               TEXT,
    created_at          TIMESTAMP NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS ix_payment_lease ON payment(lease_id);
CREATE INDEX IF NOT EXISTS ix_payment_date ON payment(paid_on);

-- ============================
-- Prevent multiple active leases per property
-- ============================
CREATE UNIQUE INDEX IF NOT EXISTS ux_active_lease_per_property
ON lease(property_id)
WHERE end_date IS NULL;


-- Existing V1 schema: 0002.sql
ALTER TABLE tenant
ADD COLUMN IF NOT EXISTS current_amount_outstanding NUMERIC(12,2) NOT NULL DEFAULT 0;


-- Existing V1 schema: 0004.sql
-- =========================================
-- 0004.sql - Statement ledger table (statement_sdt)
-- =========================================

CREATE TABLE IF NOT EXISTS statement_sdt (
    id              BIGSERIAL PRIMARY KEY,
    property_id     INTEGER NOT NULL REFERENCES property(id) ON DELETE CASCADE,
    tenant_id       INTEGER NOT NULL REFERENCES tenant(id) ON DELETE CASCADE,
    lease_id        INTEGER NOT NULL REFERENCES lease(id) ON DELETE CASCADE,
    entry_date      DATE NOT NULL,
    entry_type      VARCHAR(50) NOT NULL,
    description     VARCHAR(300) NOT NULL,
    amount          NUMERIC(12,2) NOT NULL,
    source_table    VARCHAR(50) NOT NULL,
    source_id       BIGINT NOT NULL,
    created_at      TIMESTAMP NOT NULL DEFAULT NOW(),
    updated_at      TIMESTAMP NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_statement_sdt_source
ON statement_sdt(source_table, source_id);

CREATE INDEX IF NOT EXISTS ix_statement_sdt_lease_date
ON statement_sdt(lease_id, entry_date);

CREATE INDEX IF NOT EXISTS ix_statement_sdt_property_tenant_date
ON statement_sdt(property_id, tenant_id, entry_date);

-- Backfill from existing rows
INSERT INTO statement_sdt (property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
SELECT l.property_id,
       l.tenant_id,
       rr.lease_id,
       rr.effective_from,
       'Rent',
       'Rental',
       rr.amount,
       'rent_rate',
       rr.id
FROM rent_rate rr
JOIN lease l ON l.id = rr.lease_id
ON CONFLICT (source_table, source_id) DO NOTHING;

INSERT INTO statement_sdt (property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
SELECT l.property_id,
       l.tenant_id,
       sc.lease_id,
       sc.billing_period,
       'Service',
       CONCAT(COALESCE(st.name, 'Service'), ' charge'),
       sc.amount,
       'service_charge',
       sc.id
FROM service_charge sc
JOIN lease l ON l.id = sc.lease_id
LEFT JOIN service_type st ON st.id = sc.service_type_id
ON CONFLICT (source_table, source_id) DO NOTHING;

INSERT INTO statement_sdt (property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
SELECT l.property_id,
       l.tenant_id,
       p.lease_id,
       p.paid_on,
       'Payment',
       'Payment received, thank you',
       -p.amount,
       'payment',
       p.id
FROM payment p
JOIN lease l ON l.id = p.lease_id
ON CONFLICT (source_table, source_id) DO NOTHING;


-- Existing V1 schema: 0005.sql
ALTER TABLE tenant
ADD COLUMN IF NOT EXISTS deposit_held NUMERIC(12,2) NOT NULL DEFAULT 0;


-- Existing V1 schema: 0006.sql
ALTER TABLE tenant
ADD COLUMN IF NOT EXISTS payment_reference VARCHAR(200);

CREATE INDEX IF NOT EXISTS ix_tenant_payment_reference
ON tenant(payment_reference);

-- Backfill seeded/default tenants so the all-renter bank PDF matching has
-- a reference value immediately after this migration is applied.
UPDATE tenant
SET payment_reference = 'Heino Huur'
WHERE full_name IN ('Default Tenant', 'Demo Tenant - Alex Smith')
  AND COALESCE(payment_reference, '') = '';


-- Existing V1 schema: 0010.sql
-- =========================================
-- 0010.sql - Manual admin statement rows
-- =========================================
-- Manual rows are used for ad-hoc bills/credits/notes such as damage repairs,
-- noise complaints, owner adjustments, and other items that do not come from a PDF.

CREATE TABLE IF NOT EXISTS manual_statement_entry (
    id              BIGSERIAL PRIMARY KEY,
    lease_id        INTEGER NOT NULL REFERENCES lease(id) ON DELETE CASCADE,
    entry_date      DATE NOT NULL,
    entry_type      VARCHAR(50) NOT NULL DEFAULT 'Manual',
    description     VARCHAR(300) NOT NULL,
    amount          NUMERIC(12,2) NOT NULL DEFAULT 0,
    notes           TEXT,
    created_at      TIMESTAMP NOT NULL DEFAULT NOW(),
    updated_at      TIMESTAMP NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS ix_manual_statement_entry_lease_date
ON manual_statement_entry(lease_id, entry_date);


-- Existing V1 schema: 0011.sql
-- =========================================
-- 0011.sql - Property tax ledger entries
-- =========================================
-- Tax ledger rows track property-level income and expenses that should be used
-- for owner/tax reporting without appearing on tenant statements.

CREATE TABLE IF NOT EXISTS property_tax_entry (
    id              BIGSERIAL PRIMARY KEY,
    property_id     INTEGER NOT NULL REFERENCES property(id) ON DELETE CASCADE,
    entry_date      DATE NOT NULL,
    description     VARCHAR(300) NOT NULL,
    entry_type      VARCHAR(20) NOT NULL,
    amount          NUMERIC(12,2) NOT NULL,
    source_file_id  BIGINT REFERENCES source_file(id) ON DELETE SET NULL,
    created_at      TIMESTAMP NOT NULL DEFAULT NOW(),
    updated_at      TIMESTAMP NOT NULL DEFAULT NOW(),
    CONSTRAINT ck_property_tax_entry_type CHECK (entry_type IN ('Income', 'Expense')),
    CONSTRAINT ck_property_tax_entry_amount_sign CHECK (
        (entry_type = 'Income' AND amount >= 0)
        OR (entry_type = 'Expense' AND amount <= 0)
    )
);

CREATE INDEX IF NOT EXISTS ix_property_tax_entry_property_date
ON property_tax_entry(property_id, entry_date);

CREATE INDEX IF NOT EXISTS ix_property_tax_entry_source_file
ON property_tax_entry(source_file_id);

