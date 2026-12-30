using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Npgsql;

internal static class LocalMigrationRunner
{
    internal static readonly string[] LegacyTables =
    [
        "property", "tenant", "lease", "rent_rate", "service_type", "source_file",
        "service_charge", "payment", "statement_sdt", "manual_statement_entry", "property_tax_entry"
    ];

    private static readonly string[] UpgradeScripts =
    [
        "V2Settings.sql", "V2LedgerEditing.sql", "V2Administration.sql",
        "V2DocumentImports.sql", "V2DocumentStorage.sql", "V2SupplierTemplates.sql",
        "V2SupplierInvoiceKeys.sql", "V2MonthlyChecklist.sql", "V2RentHistory.sql"
    ];

    public static async Task InitializeAsync(NpgsqlConnection db, string connection, bool upgrade,
        IConfiguration configuration)
    {
        var empty = !await ExistsAsync(db, """
            SELECT EXISTS (SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname NOT IN ('pg_catalog','information_schema')
                AND n.nspname NOT LIKE 'pg_%' AND c.relkind IN ('r','p','v','m','S','f'));
            """);

        if (upgrade)
        {
            if (empty)
                await PostgresBackupRestore.RestoreAsync(connection, configuration);
            else
                Console.WriteLine("Local test database already exists; skipping backup restore.");
            if (await ExistsAsync(db, "SELECT to_regclass('public.v2_demo_bootstrap') IS NOT NULL;"))
                throw new InvalidOperationException("The upgrade database contains a demo bootstrap marker. Refusing to migrate it.");
        }
        else if (!empty && !await ExistsAsync(db, "SELECT to_regclass('public.v2_demo_bootstrap') IS NOT NULL;"))
            throw new InvalidOperationException("Non-empty database is not a recognised demo database. Refusing to seed.");

        await using var tx = await db.BeginTransactionAsync();
        if (!upgrade && empty)
        {
            await RunAsync(db, tx, await ReadScriptAsync("Baseline.sql"));
            await RunAsync(db, tx, await ReadScriptAsync("DemoSeed.sql"));
            await RunAsync(db, tx, "CREATE TABLE v2_demo_bootstrap (id integer PRIMARY KEY); INSERT INTO v2_demo_bootstrap VALUES (1);");
        }

        // Capture all original columns/rows before any upgrade; verify them again before commit.
        var snapshots = new List<TableSnapshot>();
        foreach (var table in LegacyTables)
        {
            var columns = await ColumnsAsync(db, tx, table);
            if (columns.Count == 0 || !columns.Contains("id"))
                throw new InvalidOperationException($"Missing required legacy table or ID: public.{table}. Use a complete V1 database backup.");
            if (upgrade)
                snapshots.Add(new(table, columns, await FingerprintAsync(db, tx, table, columns)));
        }

        await RunAsync(db, tx, """
            CREATE TABLE IF NOT EXISTS v2_schema_migration (
                name text PRIMARY KEY, sha256 varchar(64) NOT NULL,
                applied_at timestamptz NOT NULL DEFAULT now()
            );
            """);
        foreach (var script in UpgradeScripts)
            await ApplyVersionedScriptAsync(db, tx, script);

        // The additive schema migrations must leave every original value unchanged.
        foreach (var snap in snapshots)
            if (snap.Fingerprint != await FingerprintAsync(db, tx, snap.Table, snap.Columns))
                throw new InvalidOperationException($"Existing records changed during migration in {snap.Table}; rolling back the upgrade.");

        // Explicit, audited data repair is intentionally separate from the schema-only
        // fingerprint check. It owns its own target fingerprints and duplicate guards,
        // runs only in the local backup upgrade mode, and shares the transaction.
        if (upgrade)
        {
            Console.WriteLine("Verified original records in all 11 legacy rental tables before data corrections.");
            await ApplyVersionedScriptAsync(db, tx, "V2January2027Reconciliation.sql");
        }

        await tx.CommitAsync();
    }

    private static async Task ApplyVersionedScriptAsync(NpgsqlConnection db, NpgsqlTransaction tx, string script)
    {
        var sql = await ReadScriptAsync(script);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql.Replace("\r\n", "\n"))));
        await using var lookup = new NpgsqlCommand("SELECT sha256 FROM v2_schema_migration WHERE name = @name", db, tx);
        lookup.Parameters.AddWithValue("name", script);
        if (await lookup.ExecuteScalarAsync() is string applied)
        {
            if (applied != hash)
                throw new InvalidOperationException($"Previously applied migration {script} has changed. Add a new migration instead.");
            return;
        }
        Console.WriteLine($"Applying {script}");
        await RunAsync(db, tx, sql);
        await using var record = new NpgsqlCommand("INSERT INTO v2_schema_migration(name, sha256) VALUES (@name, @hash)", db, tx);
        record.Parameters.AddWithValue("name", script);
        record.Parameters.AddWithValue("hash", hash);
        await record.ExecuteNonQueryAsync();
    }

    private sealed record TableSnapshot(string Table, List<string> Columns, string Fingerprint);

    private static async Task<List<string>> ColumnsAsync(NpgsqlConnection db, NpgsqlTransaction tx, string table)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT column_name FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = @table ORDER BY ordinal_position
            """, db, tx);
        cmd.Parameters.AddWithValue("table", table);
        await using var reader = await cmd.ExecuteReaderAsync();
        var columns = new List<string>();
        while (await reader.ReadAsync()) columns.Add(reader.GetString(0));
        return columns;
    }

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

    private static async Task<string> FingerprintAsync(NpgsqlConnection db, NpgsqlTransaction tx,
        string table, List<string> columns)
    {
        var sql = $"SELECT row_to_json(t)::text FROM (SELECT {string.Join(", ", columns.Select(Quote))} FROM public.{Quote(table)} ORDER BY id) t";
        await using var cmd = new NpgsqlCommand(sql, db, tx) { CommandTimeout = 300 };
        await using var reader = await cmd.ExecuteReaderAsync();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (await reader.ReadAsync())
        {
            hash.AppendData(Encoding.UTF8.GetBytes(reader.GetString(0)));
            hash.AppendData(new byte[] { 10 });
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static Task<string> ReadScriptAsync(string script) =>
        File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", script));

    private static async Task<bool> ExistsAsync(NpgsqlConnection db, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, db);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task RunAsync(NpgsqlConnection db, NpgsqlTransaction tx, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, db, tx) { CommandTimeout = 300 };
        await cmd.ExecuteNonQueryAsync();
    }
}
