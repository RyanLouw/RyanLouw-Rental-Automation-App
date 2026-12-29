-- Additive; never delete or modify original files.
CREATE TABLE IF NOT EXISTS v2_drive_connection (
    "Id" integer PRIMARY KEY CHECK ("Id"=1),
    "AccountSubject" text NOT NULL, "Email" text NOT NULL, "RootId" text NOT NULL,
    "RootName" text NOT NULL, "ProtectedToken" text NOT NULL
);
CREATE TABLE IF NOT EXISTS v2_document_storage (
    "Id" bigserial PRIMARY KEY, "SourceFileId" bigint NOT NULL REFERENCES source_file(id),
    "Key" text NOT NULL UNIQUE, "PropertyId" integer NOT NULL REFERENCES property(id),
    "PropertyName" text NOT NULL, "Month" date NOT NULL, "Category" text NOT NULL, "FileName" text NOT NULL,
    "Status" text NOT NULL, "Attempts" integer NOT NULL DEFAULT 0, "NextAttempt" timestamptz NOT NULL,
    "LockedUntil" timestamptz, "Claim" text, "AccountSubject" text, "RootId" text, "RemoteId" text, "Error" text
);
CREATE INDEX IF NOT EXISTS ix_v2_document_storage_work ON v2_document_storage("Status","NextAttempt");
