#!/usr/bin/env bash
# Only synthetic data is used. Never use the real backup in CI.
set -euo pipefail
export PGHOST=127.0.0.1 PGPORT=5432 PGUSER=rentaldemo PGPASSWORD=local_demo_ci_password
export RentalDemo__Mode=UpgradeTest
export ConnectionStrings__rentaldb='Host=127.0.0.1;Port=5432;Database=rentaldb_v2_test;Username=rentaldemo;Password=local_demo_ci_password'
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

psql -d rentaldb_v2_demo -v ON_ERROR_STOP=1 -c 'CREATE DATABASE rentaldb_v2_test'
psql -d rentaldb_v2_demo -v ON_ERROR_STOP=1 -c 'CREATE DATABASE rentaldb_v1_fixture'
pg_dump -Fc -d rentaldb_v1_fixture -f "$tmp/incomplete.backup"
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
pg_dump -Fc -d rentaldb_v1_fixture -f "$tmp/fixture.backup"
export RentalDemo__BackupPath="$tmp/fixture.backup"
dotnet run --project RLRentalApp.Migrations -c Release --no-build --no-launch-profile
test "$before" = "$(snapshot rentaldb_v2_test)"
test "$(psql -At -d rentaldb_v2_test -c 'SELECT count(*) FROM v2_schema_migration')" = 8
test "$(psql -At -d rentaldb_v2_test -c "SELECT to_regclass('public.v2_demo_bootstrap') IS NULL")" = t
test "$(psql -At -d rentaldb_v2_test -c "SELECT count(*) FROM property WHERE name = 'Upgrade fixture sentinel'")" = 1
test "$(psql -At -d rentaldb_v2_test -c 'SELECT count(*) FROM "AspNetUsers"')" = 1
# Restart without the archive: restore must not repeat, and records must be unchanged.
rm "$tmp/fixture.backup"
dotnet run --project RLRentalApp.Migrations -c Release --no-build --no-launch-profile
test "$before" = "$(snapshot rentaldb_v2_test)"
test "$(psql -At -d rentaldb_v2_test -c 'SELECT count(*) FROM v2_schema_migration')" = 8
echo "Restore, migration history, incomplete archive rejection, and restart passed."
