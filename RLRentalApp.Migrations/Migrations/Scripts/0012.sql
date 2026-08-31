CREATE TABLE IF NOT EXISTS property_service_pdf_profile (
    property_id  INTEGER NOT NULL REFERENCES property(id) ON DELETE CASCADE,
    service_key  VARCHAR(30) NOT NULL,
    search_terms VARCHAR(500) NOT NULL DEFAULT '',
    updated_at   TIMESTAMP NOT NULL DEFAULT NOW(),
    PRIMARY KEY (property_id, service_key),
    CONSTRAINT ck_property_service_pdf_profile_key
        CHECK (service_key IN ('electricity', 'water', 'sewerage', 'refuse'))
);
