#!/usr/bin/env bash
# Exercise the real correction SQL against a wholly synthetic sample.
# Replace only its three expected fingerprints in a temporary test copy.
set -euo pipefail
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
db=rentaldb_v2_reconciliation_fixture
psql -d rentaldb_v2_demo -v ON_ERROR_STOP=1 -c "CREATE DATABASE $db"
run() { psql -d "$db" -v ON_ERROR_STOP=1 "$@"; }

run -f RLRentalApp.Migrations/Sql/Baseline.sql
run -f RLRentalApp.Migrations/Sql/V2LedgerEditing.sql
run -f RLRentalApp.Migrations/Sql/V2Administration.sql
run <<'SQL'
INSERT INTO property(id,name,created_at)
SELECT id,'Synthetic property '||id,TIMESTAMP '2026-01-01' FROM generate_series(1,4) id;
INSERT INTO tenant(id,full_name) VALUES (1,'Synthetic tenant');
INSERT INTO lease(id,property_id,tenant_id,start_date)
VALUES (1,3,1,'2026-01-01'),(5,4,1,'2026-01-01');
INSERT INTO statement_sdt(id,property_id,tenant_id,lease_id,entry_date,entry_type,description,amount,source_table,source_id,created_at)
VALUES
 (150,3,1,1,'2026-12-01','Service','Synthetic water',111,'service_charge',150,'2026-11-30'),
 (151,3,1,1,'2026-12-01','Service','Synthetic power',222,'service_charge',151,'2026-11-30'),
 (161,4,1,5,'2026-11-01','Rent','Synthetic rent',333,'rent_rate',161,'2026-11-30'),
 (175,4,1,5,'2026-12-01','Rent','Synthetic rent',333,'rent_rate',175,'2026-12-28');
INSERT INTO property_tax_entry(id,property_id,entry_date,description,entry_type,amount,created_at)
SELECT id,CASE WHEN id<=92 THEN 3 ELSE 1 END,'2026-12-01','Synthetic expense','Expense',-id,'2026-12-01'
FROM (SELECT generate_series(79,92) AS id UNION ALL SELECT generate_series(98,103)) ids;
SQL

# The genuine migration must be a no-op against a nonmatching backup.
run -f RLRentalApp.Migrations/Sql/V2January2027Reconciliation.sql
test "$(run -At -c "SELECT count(*) FROM v2_ledger_audit")" = 0
test "$(run -At -c "SELECT count(*) FROM v2_admin_audit")" = 0

# Derive the synthetic fingerprints from the seed records and dates; never disclose
# real records or let the production migration take arbitrary expected hashes.
run -At > "$tmp/hashes" <<'SQL'
SELECT encode(sha256(convert_to(string_agg(
 concat_ws('|',id,name,to_char(created_at,'YYYY-MM-DD HH24:MI:SS.US')),
 E'\n' ORDER BY id),'UTF8')),'hex') FROM property;
SELECT encode(sha256(convert_to(string_agg(
 concat_ws('|',id,property_id,tenant_id,lease_id,entry_type,description,source_table,source_id,
 amount::text,to_char(created_at,'YYYY-MM-DD HH24:MI:SS.US')),
 E'\n' ORDER BY id),'UTF8')),'hex') FROM statement_sdt;
SELECT encode(sha256(convert_to(string_agg(
 concat_ws('|',id,property_id,description,entry_type,amount::text,coalesce(source_file_id::text,''),
 to_char(created_at,'YYYY-MM-DD HH24:MI:SS.US')),
 E'\n' ORDER BY id),'UTF8')),'hex') FROM property_tax_entry;
SQL
python3 - "$tmp" <<'PY'
import pathlib, re, sys
tmp = pathlib.Path(sys.argv[1])
source = pathlib.Path('RLRentalApp.Migrations/Sql/V2January2027Reconciliation.sql').read_text()
hashes = (tmp / 'hashes').read_text().splitlines()
assert len(hashes) == 3 and all(re.fullmatch('[0-9a-f]{64}', h) for h in hashes)
assert len(re.findall("'[0-9a-f]{64}'", source)) == 3
values = iter(hashes)
(tmp / 'synthetic.sql').write_text(re.sub("'[0-9a-f]{64}'", lambda _: "'" + next(values) + "'", source))
PY

# Abort on altered amounts and on a competing January charge, without partial edits.
run -c "UPDATE statement_sdt SET amount=999 WHERE id=150"
if run -f "$tmp/synthetic.sql" > "$tmp/drift" 2>&1; then
    echo 'Unexpectedly accepted changed target record'; exit 1
fi
grep -q 'expected legacy records differ' "$tmp/drift"
test "$(run -At -c "SELECT count(*) FROM v2_ledger_audit")" = 0
run -c "UPDATE statement_sdt SET amount=111 WHERE id=150"
run -c "INSERT INTO statement_sdt(id,property_id,tenant_id,lease_id,entry_date,entry_type,description,amount,source_table,source_id) VALUES(900,4,1,5,'2027-01-01','Rent','Synthetic duplicate',333,'rent_rate',900)"
if run -f "$tmp/synthetic.sql" > "$tmp/duplicate" 2>&1; then
    echo 'Unexpectedly accepted duplicate rent'; exit 1
fi
grep -q 'duplicate rent' "$tmp/duplicate"
test "$(run -At -c "SELECT count(*) FROM v2_ledger_audit")" = 0
test "$(run -At -c "SELECT count(*) FROM v2_admin_audit")" = 0
run -c 'DELETE FROM statement_sdt WHERE id=900'

before="$(run -At -c 'SELECT count(*),sum(amount) FROM statement_sdt; SELECT count(*),sum(amount) FROM property_tax_entry')"
run -f "$tmp/synthetic.sql"
test "$before" = "$(run -At -c 'SELECT count(*),sum(amount) FROM statement_sdt; SELECT count(*),sum(amount) FROM property_tax_entry')"
test "$(run -At -c "SELECT string_agg(entry_date::text,',' ORDER BY id) FROM statement_sdt")" = '2026-11-01,2026-11-01,2026-12-01,2027-01-01'
test "$(run -At -c "SELECT count(*) FROM property_tax_entry WHERE entry_date='2026-11-01'")" = 20
test "$(run -At -c "SELECT count(*) FROM statement_sdt WHERE v2_version=1")" = 4
test "$(run -At -c "SELECT count(*) FROM v2_ledger_audit WHERE actor_id='migration:jan2027' AND before_json->>'entry_date'<>after_json->>'entry_date'")" = 4
test "$(run -At -c "SELECT count(*) FROM v2_admin_audit WHERE actor_id='migration:jan2027' AND before_json->>'entry_date'='2026-12-01' AND after_json->>'entry_date'='2026-11-01'")" = 20
run -f "$tmp/synthetic.sql"
test "$(run -At -c "SELECT count(*) FROM v2_ledger_audit")" = 4
test "$(run -At -c "SELECT count(*) FROM v2_admin_audit")" = 20
echo 'January reconciliation: unrelated database, matching dates, amount and count invariants, audit, duplicate rejection, drift rejection and retry passed.'
