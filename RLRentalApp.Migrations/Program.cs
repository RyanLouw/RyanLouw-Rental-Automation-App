using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using RLRentalApp.DataAccess;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.ServiceDefaults;

var builder = Host.CreateApplicationBuilder(args);
builder.AddServiceDefaults();

var connection = builder.Configuration.GetConnectionString("rentaldb")
    ?? throw new InvalidOperationException("Start the Aspire AppHost to supply the demo database.");
var databaseName = new NpgsqlConnectionStringBuilder(connection).Database;
if (!builder.Environment.IsDevelopment() || !builder.Configuration.GetValue<bool>("RentalDemo:Enabled")
    || databaseName != "rentaldb_v2_demo")
    throw new InvalidOperationException("Demo bootstrap can only run against the Aspire development database.");

builder.Services.AddRentalDataAccess(connection);
using var host = builder.Build();
await using var scope = host.Services.CreateAsyncScope();
await DemoDatabase.InitializeAsync(connection, scope.ServiceProvider);
Console.WriteLine("Demo database ready.");

internal static class DemoDatabase
{
    public static async Task InitializeAsync(string connection, IServiceProvider services)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        await RunAsync(db, tx, "CREATE TABLE IF NOT EXISTS v2_demo_bootstrap (id integer PRIMARY KEY);");
        await RunAsync(db, tx, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", "V2Settings.sql")));
        await using var marker = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM v2_demo_bootstrap WHERE id = 1);", db, tx);
        if (!(bool)(await marker.ExecuteScalarAsync())!)
        {
            await RunAsync(db, tx, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", "Baseline.sql")));
            await RunAsync(db, tx, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", "DemoSeed.sql")));
            await RunAsync(db, tx, "INSERT INTO v2_demo_bootstrap VALUES (1);");
        }
        await RunAsync(db, tx, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", "V2LedgerEditing.sql")));
        await RunAsync(db, tx, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", "V2Administration.sql")));
        await RunAsync(db, tx, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", "V2DocumentImports.sql")));
        await RunAsync(db, tx, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", "V2DocumentStorage.sql")));
        await RunAsync(db, tx, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", "V2SupplierTemplates.sql")));
        await RunAsync(db, tx, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", "V2SupplierInvoiceKeys.sql")));
        await RunAsync(db, tx, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", "V2MonthlyChecklist.sql")));
        await tx.CommitAsync();

        var auth = services.GetRequiredService<AuthDbContext>();
        await using var identityExists = new NpgsqlCommand("SELECT to_regclass('public.\"AspNetUsers\"') IS NOT NULL;", db);
        if (!(bool)(await identityExists.ExecuteScalarAsync())!)
            await auth.Database.ExecuteSqlRawAsync(auth.Database.GenerateCreateScript());

        var users = services.GetRequiredService<UserManager<IdentityUser>>();
        const string email = "demo@rental.local";
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
            EnsureSucceeded(await users.CreateAsync(user, "DemoRental!2027"));
        }
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roles.RoleExistsAsync("Admin"))
            EnsureSucceeded(await roles.CreateAsync(new IdentityRole("Admin")));
        if (!await users.IsInRoleAsync(user,"Admin"))
            EnsureSucceeded(await users.AddToRoleAsync(user,"Admin"));
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
    }

    private static async Task RunAsync(NpgsqlConnection db, NpgsqlTransaction tx, string sql)
    {
        await using var command = new NpgsqlCommand(sql, db, tx);
        await command.ExecuteNonQueryAsync();
    }
}
