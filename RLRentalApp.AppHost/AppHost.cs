var builder = DistributedApplication.CreateBuilder(args);

// This database is exclusively for local development. No production connection is accepted.
var postgres = builder.AddPostgres("postgres").WithDataVolume();
var database = postgres.AddDatabase("rentaldb", "rentaldb_v2_demo");

var migrations = builder.AddProject<Projects.RLRentalApp_Migrations>("database-migrations")
    .WithReference(database)
    .WaitFor(database)
    .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
    .WithEnvironment("RentalDemo__Enabled", "true");

builder.AddProject<Projects.RLRentalApp_Web>("web")
    .WithReference(database)
    .WaitForCompletion(migrations)
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("RentalDemo__Enabled", "true")
    .WithHttpHealthCheck("/health");

await builder.Build().RunAsync();
