-- Additive history validation metadata, no financial entries are created or edited.
ALTER TABLE property ADD COLUMN IF NOT EXISTS v2_rent_tracking_start date;

CREATE TABLE IF NOT EXISTS v2_rent_history_review (
    "PropertyId" integer NOT NULL REFERENCES property(id),
    "LeaseScopeId" integer NOT NULL CHECK ("LeaseScopeId" >= 0),
    "Month" date NOT NULL CHECK (EXTRACT(DAY FROM "Month") = 1),
    "Approved" boolean NOT NULL,
    "Fingerprint" varchar(64) NOT NULL,
    "Version" integer NOT NULL,
    "Reason" varchar(500) NOT NULL,
    "ActorName" text NOT NULL,
    "ChangedAt" timestamptz NOT NULL,
    PRIMARY KEY ("PropertyId","LeaseScopeId","Month")
);
