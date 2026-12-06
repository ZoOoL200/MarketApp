using System.ComponentModel.DataAnnotations;
namespace MarketApp.Application.DTOs.Pricing;
public sealed class BulkPriceSelection
{
    public Guid? CategoryId { get; set; }
    public Guid? BranchId { get; set; }
    [Required] public string Mode { get; set; } = "Percentage";
    public decimal Value { get; set; }
}
public sealed class ApplyBulkPricesDto
{
    public Guid ClientOperationId { get; set; }
    public Guid ExchangeRateId { get; set; }
    [Required, StringLength(64, MinimumLength = 64)] public string PreviewHash { get; set; } = "";
    [Required] public BulkPriceSelection Selection { get; set; } = new();
    [Required, StringLength(400, MinimumLength = 3)] public string Reason { get; set; } = "";
}
public record BulkPriceOption(Guid Id, string Name);
public record BulkPriceOptions(IReadOnlyList<BulkPriceOption> Categories, IReadOnlyList<BulkPriceOption> Branches);
public record BulkPriceRow(Guid PriceId, Guid ProductId, string ProductName, Guid CategoryId, string CategoryName,
    Guid BranchId, string BranchName, int Revision, decimal? BaselineUsd, decimal? OldMinimumUsd,
    decimal? OldMinimumSdg, decimal? NewMinimumUsd, decimal? NewMinimumSdg, bool Changed, string? Issue);
public record BulkPricePreview(Guid ExchangeRateId, decimal SdgPerUsd, string PreviewHash,
    IReadOnlyList<BulkPriceRow> Rows, int ChangedCount, bool CanApply);
public record BulkPriceReceipt(Guid ClientOperationId, DateTime AppliedAtUtc, Guid AppliedByUserId,
    Guid ExchangeRateId, decimal SdgPerUsd, BulkPriceSelection Selection, string Reason,
    int ChangedCount, IReadOnlyList<BulkPriceRow> Rows);
public record BulkPriceSummary(Guid ClientOperationId, DateTime AppliedAtUtc, Guid AppliedByUserId,
    int MatchedCount, int ChangedCount, string Reason);
