var builder = DistributedApplication.CreateBuilder(args);

// Default to the production-backup upgrade rehearsal; demo remains opt-in.
var mode = builder.Configuration["RentalDemo:Mode"] ?? "UpgradeTest";
if (mode is not ("Demo" or "UpgradeTest"))
    throw new InvalidOperationException("RentalDemo:Mode must be Demo or UpgradeTest.");

var backupPath = Path.GetFullPath(builder.Configuration["RentalDemo:BackupPath"]
    ?? Path.Combine(builder.AppHostDirectory, "..", "RLRentalApp.Migrations", "Sql", "LocalBackup",
        "dump-postgres-202612291801.backup"), builder.AppHostDirectory);

// Separate persistent databases; neither mode touches the production server.
var postgres = builder.AddPostgres("postgres").WithDataVolume();
var database = postgres.AddDatabase("rentaldb", mode == "Demo" ? "rentaldb_v2_demo" : "rentaldb_v2_test");

var migrations = builder.AddProject<Projects.RLRentalApp_Migrations>("database-migrations")
    .WithReference(database)
    .WaitFor(database)
    .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
    .WithEnvironment("RentalDemo__Enabled", "true")
    .WithEnvironment("RentalDemo__Mode", mode)
    .WithEnvironment("RentalDemo__BackupPath", backupPath);

if (builder.Configuration["RentalDemo:PgRestorePath"] is { Length: > 0 } restorePath)
    migrations.WithEnvironment("RentalDemo__PgRestorePath", restorePath);

builder.AddProject<Projects.RLRentalApp_Web>("web")
    .WithReference(database)
    .WaitForCompletion(migrations)
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("RentalDemo__Enabled", "true")
    .WithEnvironment("RentalDemo__Mode", mode)
    .WithHttpHealthCheck("/health");

await builder.Build().RunAsync();
