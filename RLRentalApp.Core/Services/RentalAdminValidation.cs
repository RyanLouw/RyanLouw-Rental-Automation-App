using RLRentalApp.Core.Models.DTOs;
using System.ComponentModel.DataAnnotations;

namespace RLRentalApp.Core.Services;

public static class RentalAdminValidation
{
    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    public static bool ReasonValid(string? reason) => Clean(reason) is { Length: <= 500 };
    public static bool DateValid(DateOnly date) => date.Year is >= 1900 and <= 9998;
    public static bool MoneyValid(decimal amount) => amount >= 0 && amount <= 9999999999.99m && decimal.Round(amount, 2) == amount;
    public static bool Fits(string? value, int max) => value is null || value.Length <= max;
    public static bool EmailValid(string? email) => email is null || new EmailAddressAttribute().IsValid(email);
    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime.AddHours(2));
    public static AdminChangeContextDto Context(TimeProvider clock, AuditActorDto actor, string reason) =>
        new(actor, clock.GetUtcNow(), reason.Trim());
}
