using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Claims;
using MarketApp.Web.Models.Authentication;
using MarketApp.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MarketApp.Web.Pages.Account;

[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LoginModel(
    AuthApiClient authApi,
    WebSessionStore sessions) : PageModel
{
    [BindProperty]
    public LoginInput Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return LocalRedirect("/");
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            var requestStartedAt = DateTimeOffset.UtcNow;

            var login = await authApi.LoginAsync(
                new LoginRequest(
                    Input.UserName.Trim(),
                    Input.Password),
                HttpContext.RequestAborted);

            if (login is null)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "اسم المستخدم أو كلمة المرور غير صحيحة، أو الحساب غير متاح.");

                return Page();
            }

            var user = await authApi.GetCurrentUserAsync(
                login.AccessToken,
                HttpContext.RequestAborted);

            if (user is null)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "تعذر التحقق من تسجيل الدخول. حاول مرة أخرى.");

                return Page();
            }

            if (!user.Roles.Contains(
                    "Stakeholder",
                    StringComparer.Ordinal))
            {
                await authApi.LogoutAsync(
                    login.AccessToken,
                    HttpContext.RequestAborted);

                ModelState.AddModelError(
                    string.Empty,
                    "يرجى تسجيل الدخول باستخدام حساب المالك.");

                return Page();
            }

            var profile = await authApi.GetUserProfileAsync(
                user.UserId,
                login.AccessToken,
                HttpContext.RequestAborted);

            var expiresAt = requestStartedAt.AddSeconds(
                login.ExpiresIn - 30);

            if (expiresAt <= DateTimeOffset.UtcNow)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "استغرق تسجيل الدخول وقتاً طويلاً. حاول مرة أخرى.");

                return Page();
            }

            var claims = new List<Claim>
            {
                new(
                    ClaimTypes.NameIdentifier,
                    user.UserId.ToString()),

                new(
                    ClaimTypes.Name,
                    user.UserName),

                new(
                    "market:session_id",
                    user.SessionId.ToString())
            };

            if (!string.IsNullOrWhiteSpace(profile?.FullName))
            {
                claims.Add(
                    new Claim(
                        "market:full_name",
                        profile.FullName.Trim()));
            }

            claims.AddRange(
                user.Roles.Select(
                    role => new Claim(ClaimTypes.Role, role)));

            var webSessionKey = sessions.Create(
                login,
                user,
                requestStartedAt);

            claims.Add(
                new Claim(
                    WebSessionStore.ClaimType,
                    webSessionKey));

            var identity = new ClaimsIdentity(
                claims,
                CookieAuthenticationDefaults.AuthenticationScheme);

            var properties = new AuthenticationProperties
            {
                IsPersistent = false,
                AllowRefresh = false,
                ExpiresUtc = WebSessionStore.GetSessionExpiry(
                    login.SessionExpiresAtUtc)
            };

            properties.StoreTokens(
                new[]
                {
                    new AuthenticationToken
                    {
                        Name = "access_token",
                        Value = login.AccessToken
                    }
                });

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                properties);

            var destination = Url.IsLocalUrl(ReturnUrl)
                ? ReturnUrl!
                : "/";

            return LocalRedirect(destination);
        }
        catch (HttpRequestException exception)
            when (exception.StatusCode == HttpStatusCode.TooManyRequests)
        {
            ModelState.AddModelError(
                string.Empty,
                "عدد المحاولات كبير. انتظر قليلاً ثم حاول مرة أخرى.");
        }
        catch (HttpRequestException)
        {
            ModelState.AddModelError(
                string.Empty,
                "تعذر الاتصال بالخدمة. حاول مرة أخرى بعد قليل.");
        }
        catch (OperationCanceledException)
            when (!HttpContext.RequestAborted.IsCancellationRequested)
        {
            ModelState.AddModelError(
                string.Empty,
                "استغرق الاتصال وقتاً طويلاً. حاول مرة أخرى.");
        }

        return Page();
    }

    public sealed class LoginInput
    {
        [Required(ErrorMessage = "أدخل اسم المستخدم.")]
        [StringLength(
            256,
            ErrorMessage = "اسم المستخدم طويل جداً.")]
        [RegularExpression(
            @"^[A-Za-z0-9._@+\-]+$",
            ErrorMessage =
                "استخدم الأحرف الإنجليزية والأرقام أو الرموز . _ @ + - دون مسافات.")]
        public string UserName { get; set; } = string.Empty;

        [Required(ErrorMessage = "أدخل كلمة المرور.")]
        [StringLength(
            1024,
            ErrorMessage = "كلمة المرور طويلة جداً.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;
    }
}