using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.ViewModels;

namespace RLRentalApp.Web.Controllers;

public sealed class AccountController(IAccountService account) : Controller
{
    [AllowAnonymous, HttpGet]
    public IActionResult Login() => View(new LoginVm());

    [AllowAnonymous, HttpPost]
    public async Task<IActionResult> Login(LoginVm vm)
    {
        if (await account.SignInAsync(vm.Email, vm.Password)) return RedirectToAction("Index", "Ledger");
        vm.Error = "Incorrect email or password.";
        vm.Password = "";
        return View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await account.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }
}
