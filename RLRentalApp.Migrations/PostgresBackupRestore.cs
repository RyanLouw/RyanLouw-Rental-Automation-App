using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Npgsql;

internal static class PostgresBackupRestore
{
    public static async Task RestoreAsync(string connection, IConfiguration configuration)
    {
        var path = configuration["RentalDemo:BackupPath"];
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new InvalidOperationException("The local test database is empty and the backup is missing. Set RentalDemo__BackupPath to the full DBeaver custom-format backup path.");
        var executable = FindExecutable(configuration["RentalDemo:PgRestorePath"]);
        var settings = new NpgsqlConnectionStringBuilder(connection);
        var list = await ExecuteAsync(executable, ["--list", path], settings.Password);
        if (list.ExitCode != 0)
            throw new InvalidOperationException("pg_restore could not read the backup. Confirm it is a PostgreSQL Custom-format dump and use a pg_restore version at least as recent as pg_dump.");

        foreach (var table in LocalMigrationRunner.LegacyTables)
        {
            if (!Regex.IsMatch(list.Output, $@"(?m)^\d+;\s+\d+\s+\d+\s+TABLE public {Regex.Escape(table)}\s")
                || !Regex.IsMatch(list.Output, $@"(?m)^\d+;\s+\d+\s+\d+\s+TABLE DATA public {Regex.Escape(table)}\s"))
                throw new InvalidOperationException($"Backup is incomplete: required table or table data for public.{table} was not found. Export the full database in DBeaver (schema and data). No restore was attempted.");
        }

        Console.WriteLine("Complete legacy table list found. Restoring into the empty local test database.");
        var restore = await ExecuteAsync(executable,
        [
            "--host", settings.Host!, "--port", settings.Port.ToString(),
            "--username", settings.Username!, "--dbname", settings.Database!,
            "--no-owner", "--no-acl", "--single-transaction", "--exit-on-error", "--no-password", path
        ], settings.Password);
        if (restore.ExitCode != 0 && restore.VersionMismatch)
            throw new InvalidOperationException("The selected pg_restore is newer than the local PostgreSQL server and uses an unsupported setting. Select a pg_restore version matching the local server and compatible with the backup archive. The restore transaction was rolled back.");
        if (restore.ExitCode != 0)
            throw new InvalidOperationException("Backup restore failed and PostgreSQL rolled back the restore transaction. Check the PostgreSQL client version and backup compatibility. Restore diagnostics may contain private data and are not printed.");
        Console.WriteLine("Backup restored successfully.");
    }

    private static string FindExecutable(string? configured)
    {
        var name = OperatingSystem.IsWindows() ? "pg_restore.exe" : "pg_restore";
        if (!string.IsNullOrWhiteSpace(configured))
            return File.Exists(configured) ? Path.GetFullPath(configured)
                : throw new InvalidOperationException("Configured RentalDemo:PgRestorePath does not exist.");

        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory.Trim('"'), name);
            if (File.Exists(candidate)) return candidate;
        }

        if (OperatingSystem.IsWindows())
        {
            var roots = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DBeaverData", "drivers", "clients"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL")
            };
            foreach (var root in roots)
            {
                if (!Directory.Exists(root)) continue;
                var candidate = Directory.EnumerateFiles(root, name, new EnumerationOptions
                    { RecurseSubdirectories = true, IgnoreInaccessible = true })
                    .OrderByDescending(p => p, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
                if (candidate is not null) return candidate;
            }
        }
        throw new InvalidOperationException("pg_restore was not found. Install PostgreSQL client tools or set RentalDemo__PgRestorePath to the pg_restore executable used by DBeaver.");
    }

    private static async Task<(int ExitCode, string Output, bool VersionMismatch)> ExecuteAsync(
        string executable, string[] arguments, string? password)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        info.Environment["PGPASSWORD"] = password ?? "";
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start pg_restore.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new InvalidOperationException("pg_restore timed out. The restore transaction was not committed if it was still running.");
        }
        // Inspect only a known compatibility diagnostic; never print potentially sensitive restore errors.
        var versionMismatch = (await error).Contains("unrecognized configuration parameter \"transaction_timeout\"", StringComparison.Ordinal);
        return (process.ExitCode, await output, versionMismatch);
    }
}
