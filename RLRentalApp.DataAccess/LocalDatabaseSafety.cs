using Npgsql;

namespace RLRentalApp.DataAccess;

public static class LocalDatabaseSafety
{
    public const string DemoMode = "Demo";
    public const string UpgradeMode = "UpgradeTest";

    public static bool Validate(string connection, bool development, bool enabled, string? mode)
    {
        mode ??= DemoMode;
        var upgrade = mode == UpgradeMode;
        var target = new NpgsqlConnectionStringBuilder(connection);
        var expectedDatabase = upgrade ? "rentaldb_v2_test" : "rentaldb_v2_demo";
        if (!development || !enabled || (mode != DemoMode && mode != UpgradeMode)
            || target.Database != expectedDatabase
            || target.Host is not ("localhost" or "127.0.0.1" or "::1"))
            throw new InvalidOperationException("Local V2 testing requires Development, RentalDemo:Enabled, a loopback PostgreSQL host and the correct dedicated database for the selected mode.");
        return upgrade;
    }
}
