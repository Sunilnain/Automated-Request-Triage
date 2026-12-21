using AutomatedRequestTriage.Models;
using AutomatedRequestTriage.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutomatedRequestTriage.Controllers;

[AllowAnonymous]
public class AccountController(UserStore users) : Controller
{
    [HttpGet]
    public IActionResult Login(string? returnUrl = null) =>
        User.Identity?.IsAuthenticated == true ? RedirectToAction("Index", "Home") : View(new LoginInput { ReturnUrl = returnUrl });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginInput input)
    {
        if (!ModelState.IsValid) return View(input);
        var user = users.Validate(input.Email, input.Password);
        if (user is null)
        {
            ModelState.AddModelError("", "Invalid email or password.");
            return View(input);
        }
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, user.ToPrincipal());
        return !string.IsNullOrEmpty(input.ReturnUrl) && Url.IsLocalUrl(input.ReturnUrl)
            ? LocalRedirect(input.ReturnUrl) : RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult Register() =>
        User.Identity?.IsAuthenticated == true ? RedirectToAction("Index", "Home") : View(new RegisterInput());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterInput input)
    {
        input.Name = input.Name?.Trim() ?? "";
        input.Email = input.Email?.Trim() ?? "";
        ModelState.Clear();
        if (!TryValidateModel(input)) return View(input);
        if (input.Team is not null && !users.AdminCodeMatches(input.AccessCode))
        {
            ModelState.AddModelError(nameof(RegisterInput.AccessCode), "Invalid admin access code.");
            return View(input);
        }
        var user = users.Register(input.Name, input.Email, input.Password, input.Team);
        if (user is null)
        {
            ModelState.AddModelError(nameof(RegisterInput.Email), "An account with this email already exists.");
            return View(input);
        }
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, user.ToPrincipal());
        TempData["Success"] = $"Welcome, {user.Name}. Your {(user.Team is { } team ? team.Label() + " admin" : "employee")} account is ready.";
        return RedirectToAction("Index", "Home");
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    public IActionResult AccessDenied() => View();
}
