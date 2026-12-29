-- Additive, idempotent. Financial transactions and old tables are untouched.
CREATE TABLE IF NOT EXISTS v2_monthly_checklist (
    "PropertyId" integer NOT NULL REFERENCES property(id),
    "LeaseScopeId" integer NOT NULL,
    "Month" date NOT NULL,
    "Step" varchar(30) NOT NULL,
    "Decision" varchar(30) NOT NULL,
    "Fingerprint" varchar(64) NOT NULL,
    "Version" integer NOT NULL DEFAULT 0,
    "Reason" varchar(500) NOT NULL,
    "ActorName" text NOT NULL,
    "ChangedAt" timestamp with time zone NOT NULL,
    PRIMARY KEY ("PropertyId","LeaseScopeId","Month","Step"),
    CHECK (EXTRACT(DAY FROM "Month") = 1),
    CHECK ("Step" IN ('Payments','Services','OwnerExpenses','Rent','Fees','Statement','Email')),
    CHECK ("Decision" IN ('Pending','Reviewed','NotApplicable')),
    CHECK (("Step" = 'OwnerExpenses' AND "LeaseScopeId" = 0) OR ("Step" <> 'OwnerExpenses' AND "LeaseScopeId" > 0))
);
CREATE INDEX IF NOT EXISTS ix_v2_monthly_checklist_month ON v2_monthly_checklist("Month","PropertyId");
