using System.ComponentModel.DataAnnotations;

namespace MarketApp.Application.DTOs.Sales;

public record PendingOfflineSaleDto(Guid Id, Guid BranchId, Guid ClientSaleId, Guid SoldByUserId, DateTime SoldAtUtc,
    decimal TotalSdg, decimal CashSdg, decimal BankakSdg, string Reason, string Status, DateTime CreatedAtUtc,
    Guid? ResolvedByUserId, DateTime? ResolvedAtUtc, string? ResolutionNote, Guid? SalesInvoiceId);
public sealed class VoidPendingSaleDto
{
    [Required, StringLength(1000, MinimumLength = 3)] public string Reason { get; set; } = "";
}

public sealed class RegisterHeartbeatDto
{
    public Guid RegisterId { get; set; }
    [Required, StringLength(100, MinimumLength = 1)] public string Name { get; set; } = "";
    [StringLength(40)] public string? AppVersion { get; set; }
    [Range(0, 100000)] public int PendingSales { get; set; }
}
// The cashier keeps selling offline for at most OfflineHours after LastSeen (BR-SAL-12), measured with server time.
public record RegisterHeartbeatResultDto(DateTime ServerTimeUtc, int OfflineHours, DateTime SellUntilUtc)
{
    /// <summary>This register's code (K1, K2…) for final offline receipt numbers.</summary>
    public string? RegisterCode { get; init; }
}
public record CashierRegisterDto(Guid Id, Guid BranchId, string Name, Guid LastUserId, DateTime LastSeenAtUtc, string? AppVersion,
    int PendingSales, bool Online)
{
    public string? Code { get; init; }
}
