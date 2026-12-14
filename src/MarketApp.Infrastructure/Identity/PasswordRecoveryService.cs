using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Authentication;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Infrastructure.Identity;

/// <summary>
/// Password recovery without e-mail (Ahmed 2026-12-14). The system admin issues a one-time code and passes it on
/// outside the app (for example WhatsApp). Only a hash is stored (in the Identity token table), valid one hour,
/// removed after use or after five wrong attempts.
/// </summary>
public class PasswordRecoveryService : IPasswordRecoveryService
{
    private const string Provider = "MarketApp";
    private const string TokenName = "ResetCode";
    private const int MaxAttempts = 5;
    private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ"; // no 0/O/1/I/L
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    private readonly AppDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public PasswordRecoveryService(AppDbContext context, UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<ResetCodeDto> IssueCodeAsync(Guid userId, Guid actorId, CancellationToken cancellationToken = default)
    {
        var actor = await _userManager.FindByIdAsync(actorId.ToString());
        var isAdmin = actor is not null && actor.IsActive && await _userManager.IsInRoleAsync(actor, AppRoles.SystemAdmin);
        var isOwner = actor is not null && actor.IsActive && await _userManager.IsInRoleAsync(actor, AppRoles.Stakeholder);
        if (!isAdmin && !isOwner)
            throw new RequestException(403, "An active owner or SystemAdmin account is required.");
        if (userId == actorId)
            throw new RequestException(400, "لا تصدر رمزاً لحسابك. اطلبه من مدير النظام.");
        var user = await _userManager.FindByIdAsync(userId.ToString())
            ?? throw new RequestException(404, "User not found.");
        // The system admin may issue for anyone; the owner only for staff (never for owners or admins).
        if (!isAdmin)
        {
            var targetRoles = await _userManager.GetRolesAsync(user);
            if (targetRoles.Count == 0 || !targetRoles.All(StaffRoles.Contains))
                throw new RequestException(403, "يستطيع المالك إصدار رمز للموظفين فقط.");
        }
        if (!user.IsActive) throw new RequestException(409, "فعّل الحساب أولاً.");

        var chars = new char[8];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        var code = new string(chars);
        var expires = DateTime.UtcNow.Add(Lifetime);

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var stored = await _userManager.SetAuthenticationTokenAsync(user, Provider, TokenName, Encode(user.Id, code, expires, 0));
        if (!stored.Succeeded) throw new RequestException(409, "تعذّر إصدار الرمز. حاول مجدداً.");
        var audit = _context.CreateAuditEvent("ApplicationUser", "PasswordResetCodeIssued");
        audit.EntityId = userId.ToString();
        audit.ChangesJson = System.Text.Json.JsonSerializer.Serialize(new { user.UserName, ExpiresAtUtc = expires });
        _context.AuditEvents.Add(audit);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new ResetCodeDto(code, expires, user.UserName!, user.FullName);
    }

    private static readonly HashSet<string> StaffRoles =
    [
        AppRoles.FinanceManager, AppRoles.SystemAuditor, AppRoles.PurchasingManager,
        AppRoles.WarehouseOperator, AppRoles.BranchManager, AppRoles.Seller
    ];

    public async Task<MarketApp.Application.Common.PagedResult<ResetTargetDto>> TargetsAsync(
        Guid actorId, MarketApp.Application.DTOs.Sales.PageQuery page, CancellationToken cancellationToken = default)
    {
        if (page.PageNumber < 1 || page.PageNumber > 1000000 || page.PageSize < 1 || page.PageSize > 100)
            throw new RequestException(400, "Invalid page.");
        var actor = await _userManager.FindByIdAsync(actorId.ToString());
        var isAdmin = actor is not null && actor.IsActive && await _userManager.IsInRoleAsync(actor, AppRoles.SystemAdmin);
        var isOwner = actor is not null && actor.IsActive && await _userManager.IsInRoleAsync(actor, AppRoles.Stakeholder);
        if (!isAdmin && !isOwner) throw new RequestException(403, "An active owner or SystemAdmin account is required.");

        var users = _context.Users.AsNoTracking().Where(u => u.Id != actorId && u.IsActive);
        if (!isAdmin)
        {
            var staff = StaffRoles.ToArray();
            users = users.Where(u =>
                _context.UserRoles.Any(m => m.UserId == u.Id)
                && !_context.UserRoles.Any(m => m.UserId == u.Id
                    && !_context.Roles.Any(r => r.Id == m.RoleId && staff.Contains(r.Name!))));
        }
        var term = page.Search?.Trim();
        if (!string.IsNullOrEmpty(term)) users = users.Where(u => u.FullName.Contains(term) || u.UserName!.Contains(term));
        var count = await users.CountAsync(cancellationToken);
        var rows = await users.OrderBy(u => u.FullName).ThenBy(u => u.Id)
            .Skip((page.PageNumber - 1) * page.PageSize).Take(page.PageSize)
            .Select(u => new { u.Id, u.FullName, u.UserName, u.IsActive }).ToListAsync(cancellationToken);
        var ids = rows.Select(r => r.Id).ToArray();
        var roles = await (from m in _context.UserRoles join r in _context.Roles on m.RoleId equals r.Id
                           where ids.Contains(m.UserId) select new { m.UserId, r.Name }).ToListAsync(cancellationToken);
        return new(rows.Select(r => new ResetTargetDto(r.Id, r.FullName, r.UserName!,
            roles.Where(x => x.UserId == r.Id).Select(x => x.Name!).Order().ToArray(), r.IsActive)).ToList(),
            count, page.PageNumber, page.PageSize);
    }

    public async Task<bool> ResetWithCodeAsync(ResetWithCodeRequestDto request, CancellationToken cancellationToken = default)
    {
        var results = new List<ValidationResult>();
        if (!Validator.TryValidateObject(request, new ValidationContext(request), results, true)) return false;

        var user = await _userManager.FindByNameAsync(request.UserName.Trim());
        if (user is null || !user.IsActive) return false;
        var raw = await _userManager.GetAuthenticationTokenAsync(user, Provider, TokenName);
        if (raw is null || !TryDecode(raw, out var hash, out var expires, out var attempts)) return false;

        var code = request.Code.Trim().Replace(" ", "").Replace("-", "").ToUpperInvariant();
        if (expires <= DateTime.UtcNow || attempts >= MaxAttempts)
        {
            await _userManager.RemoveAuthenticationTokenAsync(user, Provider, TokenName);
            return false;
        }
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(hash), Hash(user.Id, code)))
        {
            // Count the miss; the fifth wrong guess burns the code.
            if (attempts + 1 >= MaxAttempts) await _userManager.RemoveAuthenticationTokenAsync(user, Provider, TokenName);
            else await _userManager.SetAuthenticationTokenAsync(user, Provider, TokenName, Encode(hash, expires, attempts + 1));
            return false;
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var reset = await _userManager.ResetPasswordAsync(user, token, request.NewPassword);
        if (!reset.Succeeded) return false; // Code stays valid so the user can pick another password.
        await _userManager.RemoveAuthenticationTokenAsync(user, Provider, TokenName);
        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
        var now = DateTime.UtcNow;
        await _context.AuthSessions.Where(s => s.UserId == user.Id && s.RevokedAtUtc == null)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.RevokedAtUtc, now), cancellationToken);
        var audit = _context.CreateAuditEvent("ApplicationUser", "PasswordReset");
        audit.EntityId = user.Id.ToString();
        audit.ChangesJson = System.Text.Json.JsonSerializer.Serialize(new { user.UserName, ResetCode = true });
        _context.AuditEvents.Add(audit);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static byte[] Hash(Guid userId, string code)
        => SHA256.HashData(Encoding.UTF8.GetBytes(userId.ToString("N") + ":" + code));

    private static string Encode(Guid userId, string code, DateTime expires, int attempts)
        => Encode(Convert.ToBase64String(Hash(userId, code)), expires, attempts);

    private static string Encode(string hash, DateTime expires, int attempts)
        => string.Join('|', expires.Ticks.ToString(CultureInfo.InvariantCulture), attempts.ToString(CultureInfo.InvariantCulture), hash);

    private static bool TryDecode(string raw, out string hash, out DateTime expires, out int attempts)
    {
        hash = ""; expires = default; attempts = 0;
        var parts = raw.Split('|');
        if (parts.Length != 3 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out attempts)) return false;
        expires = new DateTime(ticks, DateTimeKind.Utc);
        hash = parts[2];
        return true;
    }
}
