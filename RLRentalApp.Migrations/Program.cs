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
var upgrade = LocalDatabaseSafety.Validate(connection, builder.Environment.IsDevelopment(),
    builder.Configuration.GetValue<bool>("RentalDemo:Enabled"), builder.Configuration["RentalDemo:Mode"]);

builder.Services.AddRentalDataAccess(connection);
using var host = builder.Build();
await using var scope = host.Services.CreateAsyncScope();
await using var db = new NpgsqlConnection(connection);
await db.OpenAsync();
// Serialize bootstrap and migrations, including the separate restore process.
await using var migrationLock = new NpgsqlCommand("SELECT pg_advisory_lock(78124019);", db);
await migrationLock.ExecuteNonQueryAsync();
await LocalMigrationRunner.InitializeAsync(db, connection, upgrade, builder.Configuration);
await LocalIdentity.InitializeAsync(db, scope.ServiceProvider);
Console.WriteLine(upgrade ? "Local backup upgrade database ready." : "Demo database ready.");

internal static class LocalIdentity
{
    public static async Task InitializeAsync(NpgsqlConnection db, IServiceProvider services)
    {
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

}
