using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.DataAccess.Contexts;

namespace RLRentalApp.DataAccess.Repositories;

public sealed class BillingSettingsDataAccess(RentalDbContext db) : IBillingSettingsDataAccess
{
    public async Task<BillingSettingsDto> GetAsync(CancellationToken ct) =>
        await db.BillingSettings.AsNoTracking().Where(x => x.Id == 1)
            .Select(x => new BillingSettingsDto(x.DueDay, x.AnnualInterestRate, x.LatePaymentFee))
            .SingleAsync(ct);
}
