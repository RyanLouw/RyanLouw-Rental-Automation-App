#!/usr/bin/env bash
# Only synthetic data is used. Never use the real backup in CI.
set -euo pipefail
export PGHOST=127.0.0.1 PGPORT=5432 PGUSER=rentaldemo PGPASSWORD=local_demo_ci_password
export RentalDemo__Mode=UpgradeTest
export ConnectionStrings__rentaldb='Host=127.0.0.1;Port=5432;Database=rentaldb_v2_test;Username=rentaldemo;Password=local_demo_ci_password'
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

# Use the PostgreSQL service container's native client to guarantee matching versions in CI.
# pg_restore supports reading a custom archive on stdin; the app still launches a real CLI process.
if [ -n "${CI_POSTGRES_CONTAINER:-}" ]; then
    cat > "$tmp/pg_restore" <<'RESTORE'
#!/usr/bin/env bash
set -euo pipefail
args=("$@")
last=$(($# - 1))
archive="${args[$last]}"
docker exec -i -e PGPASSWORD "$CI_POSTGRES_CONTAINER" pg_restore "${args[@]:0:$last}" < "$archive"
RESTORE
    chmod +x "$tmp/pg_restore"
    export RentalDemo__PgRestorePath="$tmp/pg_restore"
fi

dump_database() {
    if [ -n "${CI_POSTGRES_CONTAINER:-}" ]; then
        docker exec -e PGPASSWORD "$CI_POSTGRES_CONTAINER" pg_dump -h 127.0.0.1 -U "$PGUSER" -Fc -d "$1" > "$2"
    else
        pg_dump -Fc -d "$1" -f "$2"
    fi
}

psql -d rentaldb_v2_demo -v ON_ERROR_STOP=1 -c 'CREATE DATABASE rentaldb_v2_test'
psql -d rentaldb_v2_demo -v ON_ERROR_STOP=1 -c 'CREATE DATABASE rentaldb_v1_fixture'
dump_database rentaldb_v1_fixture "$tmp/incomplete.backup"
export RentalDemo__BackupPath="$tmp/incomplete.backup"
if dotnet run --project RLRentalApp.Migrations -c Release --no-build --no-launch-profile > "$tmp/rejected.log" 2>&1; then
    echo "Incomplete backup was accepted"; exit 1
fi
grep -q 'Backup is incomplete' "$tmp/rejected.log"
test "$(psql -At -d rentaldb_v2_test -c "SELECT to_regclass('public.property') IS NULL")" = t

psql -d rentaldb_v1_fixture -v ON_ERROR_STOP=1 -f RLRentalApp.Migrations/Sql/Baseline.sql
psql -d rentaldb_v1_fixture -v ON_ERROR_STOP=1 -f RLRentalApp.Migrations/Sql/DemoSeed.sql
psql -d rentaldb_v1_fixture -v ON_ERROR_STOP=1 -c "INSERT INTO property(name) VALUES ('Upgrade fixture sentinel')"
# Snapshot legacy columns only, ignoring any new V2 columns.
snapshot() {
    psql -At -d "$1" -c 'SELECT count(*), sum(amount) FROM statement_sdt; SELECT count(*),sum(amount) FROM payment; SELECT count(*) FROM property; SELECT count(*) FROM tenant; SELECT count(*) FROM lease; SELECT count(*),sum(amount) FROM property_tax_entry;'
}
before="$(snapshot rentaldb_v1_fixture)"
dump_database rentaldb_v1_fixture "$tmp/fixture.backup"
export RentalDemo__BackupPath="$tmp/fixture.backup"
dotnet run --project RLRentalApp.Migrations -c Release --no-build --no-launch-profile
test "$before" = "$(snapshot rentaldb_v2_test)"
test "$(psql -At -d rentaldb_v2_test -c 'SELECT count(*) FROM v2_schema_migration')" = 10
test "$(psql -At -d rentaldb_v2_test -c "SELECT to_regclass('public.v2_demo_bootstrap') IS NULL")" = t
test "$(psql -At -d rentaldb_v2_test -c "SELECT count(*) FROM property WHERE name = 'Upgrade fixture sentinel'")" = 1
test "$(psql -At -d rentaldb_v2_test -c 'SELECT count(*) FROM "AspNetUsers"')" = 1
# Restart without the archive: restore must not repeat, and records must be unchanged.
rm "$tmp/fixture.backup"
dotnet run --project RLRentalApp.Migrations -c Release --no-build --no-launch-profile
test "$before" = "$(snapshot rentaldb_v2_test)"
test "$(psql -At -d rentaldb_v2_test -c 'SELECT count(*) FROM v2_schema_migration')" = 10
test "$(psql -At -d rentaldb_v2_test -c "SELECT count(*) FROM v2_schema_migration WHERE name='V2January2027Reconciliation.sql'")" = 1
test "$(psql -At -d rentaldb_v2_test -c "SELECT count(*) FROM v2_ledger_audit WHERE actor_id='migration:jan2027'")" = 0
test "$(psql -At -d rentaldb_v2_test -c "SELECT count(*) FROM v2_admin_audit WHERE actor_id='migration:jan2027'")" = 0
echo "Restore, migration history, incomplete archive rejection, unrelated backup and restart passed."
bash scripts/smoke_reconciliation.sh
