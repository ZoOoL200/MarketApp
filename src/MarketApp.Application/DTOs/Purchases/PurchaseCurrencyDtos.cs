using System.ComponentModel.DataAnnotations;
namespace MarketApp.Application.DTOs.Purchases;
public sealed class PurchaseCostQuery
{
    [Range(1,1000000)] public int PageNumber { get; set; } = 1;
    [Range(1,100)] public int PageSize { get; set; } = 25;
    [StringLength(100)] public string? Search { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public bool PendingOnly { get; set; }
}
public sealed class ReviewPurchaseDto
{
    [Required] public bool? Approve { get; set; }
    [StringLength(1000)] public string? Reason { get; set; }
}

public sealed record PurchaseCostSummary(Guid Id,string Number,string SupplierName,DateOnly InvoiceDate,
    string Status,string Currency,decimal CurrencyPerUsd,decimal TotalAmount,decimal TotalUsd)
{
    public bool? FinanceApproved { get; init; }
    public string? FinanceReviewReason { get; init; }
}
public sealed record PurchaseCostLine(Guid Id,int LineNumber,Guid ProductId,string ProductName,
    decimal Quantity,decimal UnitPrice,decimal UnitCostUsd);
public sealed record PurchaseCostDetails(PurchaseCostSummary Invoice,IReadOnlyList<PurchaseCostLine> Lines);
public sealed record PurchaseRateSuggestion(string Currency,decimal? CurrencyPerUsd,string? FromInvoiceNumber,DateOnly? InvoiceDate);

public sealed record PurchaseCurrencyDto(string Code,string Name,bool IsActive);
public sealed class SavePurchaseCurrencyDto
{
    [Required, RegularExpression("^(?!SDG$)[A-Z]{3}$", ErrorMessage = "رمز العملة ثلاثة أحرف إنجليزية كبيرة (ISO 4217)، والجنيه السوداني ليس عملة شراء.")]
    public string Code { get; set; } = "";
    [Required, StringLength(100, MinimumLength = 2)] public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}
