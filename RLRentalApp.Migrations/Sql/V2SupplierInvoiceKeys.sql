-- Protect newly recognized dated invoice lines across reissued statements and both ledgers.
-- Prior import keys and existing ledger rows remain untouched.
CREATE UNIQUE INDEX IF NOT EXISTS ux_v2_supplier_invoice_row
  ON v2_import_posting(scope_id,row_key)
  WHERE row_key LIKE 'invoice-v1-%' AND kind IN ('Service','Tax','Supplier');
