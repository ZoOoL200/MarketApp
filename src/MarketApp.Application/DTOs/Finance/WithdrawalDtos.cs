using System.ComponentModel.DataAnnotations;
using MarketApp.Domain.Enums;

namespace MarketApp.Application.DTOs.Finance;

public sealed class CreateWithdrawalDto
{
    public Guid ClientRequestId { get; set; }
    [Range(typeof(decimal), "0.01", "100000000000")] public decimal Amount { get; set; }
    // True when the manager will take the cash from the branch drawer after approval.
    public bool PaidFromDrawer { get; set; }
    [Required, StringLength(1000, MinimumLength = 3)] public string Note { get; set; } = "";
}
public sealed class DecideWithdrawalDto
{
    [StringLength(1000)] public string? Note { get; set; }
    // BR-EXP-06: approving above the available balance is an advance; the owner must say so.
    public bool AllowAdvance { get; set; }
}
public sealed class WithdrawalQuery
{
    [Range(1, 1000000)] public int PageNumber { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 25;
    public WithdrawalStatus? Status { get; set; }
    // Part of the readable number, e.g. WD-KRT-20261212.
    [StringLength(100)] public string? Search { get; set; }
}
public record WithdrawalDto(Guid Id, string Number, Guid ClientRequestId, Guid BranchId, Guid ManagerUserId,
    decimal Amount, bool PaidFromDrawer, string Note, DateTime RequestedAtUtc, WithdrawalStatus Status,
    Guid? DecidedByUserId, DateTime? DecidedAtUtc, string? DecisionNote, bool IsAdvance, Guid? LedgerEntryId, Guid? DailyClosingId)
{
    // Shown to the owner while deciding: the manager's balance now and after this request.
    public decimal? AvailableBeforeSdg { get; init; }
}
