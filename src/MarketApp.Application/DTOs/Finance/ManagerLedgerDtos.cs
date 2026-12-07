using System.ComponentModel.DataAnnotations;
namespace MarketApp.Application.DTOs.Finance;
public sealed class SettlementRequest
{
    public Guid ClientOperationId { get; set; }
    public Guid ManagerUserId { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime ThroughUtc { get; set; }
    [Range(0,int.MaxValue)] public int ExpectedVersion { get; set; }
    [StringLength(64)] public string? PreviewHash { get; set; }
    [Required,StringLength(1000,MinimumLength=3)] public string Reason { get; set; } = "";
}
public sealed class ManagerPaymentRequest
{
    public Guid ClientOperationId { get; set; }
    [Range(typeof(decimal),"0.0001","1000000000000")] public decimal AmountSdg { get; set; }
    [Range(0,int.MaxValue)] public int ExpectedVersion { get; set; }
    [Required,StringLength(1000,MinimumLength=3)] public string Reason { get; set; } = "";
    [Required,StringLength(150,MinimumLength=3)] public string Reference { get; set; } = "";
    // BR-EXP-06: paying above the available balance is an advance the owner must state explicitly.
    public bool AllowAdvance { get; set; }
}
public sealed class ReversePaymentRequest
{
    public Guid ClientOperationId { get; set; }
    [Range(0,int.MaxValue)] public int ExpectedVersion { get; set; }
    [Required,StringLength(1000,MinimumLength=3)] public string Reason { get; set; } = "";
}
public record FinanceChoice(Guid Id,string Name);
public record ManagerAccountDto(Guid BranchId,Guid? ManagerUserId,DateTime? StartUtc,DateTime? ThroughUtc,
    int Version,decimal CumulativeNetSdg,decimal EntitlementSdg,decimal PaidSdg,decimal AvailableSdg,decimal LossCarrySdg);
public record SettlementPreviewDto(decimal SalesMarginSdg,decimal ReturnedMarginSdg,decimal ExpensesSdg,
    decimal CumulativeNetSdg,decimal ManagerEntitlementSdg,decimal OwnerBranchEntitlementSdg,
    decimal ChangeSdg,decimal AvailableAfterSdg,decimal LossCarrySdg,string PreviewHash);
public record ManagerEntryDto(Guid Id,Guid ClientOperationId,Guid BranchId,Guid ManagerUserId,int Sequence,
    string Kind,decimal ChangeSdg,decimal AvailableAfterSdg,decimal EntitlementSdg,decimal CumulativeNetSdg,
    DateTime ThroughUtc,Guid? ReversesEntryId,Guid CreatedByUserId,DateTime CreatedAtUtc,string Reason,string? Reference);

public record ManagerOperationStatusDto(ManagerEntryDto? Entry);
