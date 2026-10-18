using MarketApp.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MarketApp.Web.Pages.Account;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LogoutModel(
    AuthApiClient authApi,
    WebSessionStore sessions) : PageModel
{
    public IActionResult OnGet()
    {
        return LocalRedirect("/");
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var key = User.FindFirst(
            WebSessionStore.ClaimType)?.Value;

        try
        {
            await sessions.LogoutAsync(key, authApi);
        }
        finally
        {
            await HttpContext.SignOutAsync(
                CookieAuthenticationDefaults.AuthenticationScheme);
        }

        return LocalRedirect("/account/login");
    }
}