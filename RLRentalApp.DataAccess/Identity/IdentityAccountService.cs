using Microsoft.AspNetCore.Identity;
using RLRentalApp.Core.Interfaces;

namespace RLRentalApp.DataAccess.Identity;

public sealed class IdentityAccountService(SignInManager<IdentityUser> signInManager) : IAccountService
{
    public async Task<bool> SignInAsync(string email, string password)
    {
        var result = await signInManager.PasswordSignInAsync(email, password, false, true);
        return result.Succeeded;
    }
    public Task SignOutAsync() => signInManager.SignOutAsync();
}
