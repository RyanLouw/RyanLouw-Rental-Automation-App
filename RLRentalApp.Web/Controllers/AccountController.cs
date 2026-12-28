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
        if (await account.SignInAsync(vm.Email, vm.Password)) return RedirectToAction("Index", "Home");
        vm.Error = "Incorrect email or password.";
        vm.Password = "";
        return View(vm);
    }

    [AllowAnonymous, HttpGet]
    public IActionResult Denied() => StatusCode(403,"You need an administrator account to access this area.");

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await account.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }
}
