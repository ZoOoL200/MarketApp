using System.ComponentModel.DataAnnotations;

namespace MarketApp.Web.Models.StockTransfers;

public sealed record CreateStockTransferLineRequest(
    Guid ProductId,
    decimal Quantity,
    decimal BaselineUnitPrice);

public sealed record CreateStockTransferRequest(
    Guid SourceLocationId,
    Guid DestinationLocationId,
    string? Notes,
    IReadOnlyList<CreateStockTransferLineRequest> Lines);

public sealed class StockTransferDraftModel : IValidatableObject
{
    [Required(ErrorMessage = "اختر موقع المصدر.")]
    public Guid? SourceLocationId { get; set; }

    [Required(ErrorMessage = "اختر موقع الوجهة.")]
    public Guid? DestinationLocationId { get; set; }

    [StringLength(
        1000,
        ErrorMessage = "الحد الأقصى للملاحظات 1000 حرف.")]
    public string? Notes { get; set; }

    [MinLength(1, ErrorMessage = "أضف منتجاً واحداً على الأقل.")]
    [MaxLength(200, ErrorMessage = "الحد الأقصى 200 منتج.")]
    public List<StockTransferDraftLineModel> Lines { get; set; } = [];

    public decimal? TotalAmount =>
        Lines.Count > 0 && Lines.All(line => line.LineAmount.HasValue)
            ? Lines.Sum(line => line.LineAmount!.Value)
            : null;

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (SourceLocationId == Guid.Empty)
        {
            yield return new ValidationResult(
                "اختر موقع مصدر صحيحاً.",
                [nameof(SourceLocationId)]);
        }

        if (DestinationLocationId == Guid.Empty)
        {
            yield return new ValidationResult(
                "اختر موقع وجهة صحيحاً.",
                [nameof(DestinationLocationId)]);
        }

        if (SourceLocationId.HasValue
            && SourceLocationId == DestinationLocationId)
        {
            yield return new ValidationResult(
                "يجب أن يكون المصدر مختلفاً عن الوجهة.",
                [nameof(DestinationLocationId)]);
        }

        if (Lines.GroupBy(line => line.ProductId)
            .Any(group => group.Count() > 1))
        {
            yield return new ValidationResult(
                "أضف كل منتج مرة واحدة وعدّل كميته في البند نفسه.",
                [nameof(Lines)]);
        }
    }
}

public sealed class StockTransferDraftLineModel : IValidatableObject
{
    public Guid ProductId { get; set; }

    public string ProductName { get; set; } = string.Empty;

    public string ProductSku { get; set; } = string.Empty;

    [Required(ErrorMessage = "أدخل الكمية.")]
    [Range(
        typeof(decimal),
        "0.001",
        "1000000000",
        ErrorMessage = "الكمية يجب أن تكون بين 0.001 و1,000,000,000.")]
    public decimal? Quantity { get; set; } = 1m;

    [Required(ErrorMessage = "أدخل السعر الأساسي للوحدة.")]
    [Range(
        typeof(decimal),
        "0",
        "1000000000",
        ErrorMessage = "السعر الأساسي يجب أن يكون بين صفر و1,000,000,000.")]
    public decimal? BaselineUnitPrice { get; set; }

    public decimal? LineAmount =>
        Quantity is >= 0.001m and <= 1_000_000_000m
        && BaselineUnitPrice is >= 0m and <= 1_000_000_000m
            ? Quantity.Value * BaselineUnitPrice.Value
            : null;

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (ProductId == Guid.Empty)
        {
            yield return new ValidationResult(
                "المنتج غير صحيح.",
                [nameof(ProductId)]);
        }

        if (Quantity.HasValue
            && decimal.Round(Quantity.Value, 3) != Quantity.Value)
        {
            yield return new ValidationResult(
                "الكمية تدعم ثلاث خانات عشرية كحد أقصى.",
                [nameof(Quantity)]);
        }

        if (BaselineUnitPrice.HasValue
            && decimal.Round(BaselineUnitPrice.Value, 4)
                != BaselineUnitPrice.Value)
        {
            yield return new ValidationResult(
                "السعر الأساسي يدعم أربع خانات عشرية كحد أقصى.",
                [nameof(BaselineUnitPrice)]);
        }
    }
}