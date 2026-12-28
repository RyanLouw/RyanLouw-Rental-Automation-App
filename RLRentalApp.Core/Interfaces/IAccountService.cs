namespace RLRentalApp.Core.Interfaces;

public interface IAccountService
{
    Task<bool> SignInAsync(string email, string password);
    Task SignOutAsync();
}
