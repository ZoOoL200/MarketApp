using System.ComponentModel.DataAnnotations;

namespace MarketApp.Web.Models.Purchases;

public sealed record CreatePurchaseLineRequest(
    Guid ProductId,
    decimal Quantity,
    decimal UnitCost);

public sealed record CreatePurchaseRequest(
    Guid SupplierId,
    Guid InventoryLocationId,
    DateOnly InvoiceDate,
    string? SupplierInvoiceNumber,
    string? Notes,
    IReadOnlyList<CreatePurchaseLineRequest> Lines,
    string InputCurrency = "USD",
    decimal? CurrencyPerUsd = null,
    bool PaidInFull = true,
    decimal? PaidAmount = null);

public sealed class PurchaseDraftModel : IValidatableObject
{
    [Required(ErrorMessage = "اختر المورد.")]
    public Guid? SupplierId { get; set; }

    [Required(ErrorMessage = "اختر موقع الاستلام.")]
    public Guid? InventoryLocationId { get; set; }

    [Required(ErrorMessage = "اختر تاريخ الفاتورة.")]
    public DateOnly? InvoiceDate { get; set; }

    // BR-FIN-02: the supplier's invoice currency with one rate per invoice (units per 1 USD).
    public string Currency { get; set; } = "USD";

    [Range(typeof(decimal), "0.000001", "1000000", ErrorMessage = "سعر العملة مقابل الدولار يجب أن يكون موجباً.")]
    public decimal? CurrencyPerUsd { get; set; }

    // Approved 2026-12-11: «مدفوعة كاملة» by default; otherwise the amount paid now (invoice currency, may be 0).
    public bool PaidInFull { get; set; } = true;

    [Range(typeof(decimal), "0", "1000000000000", ErrorMessage = "المبلغ المدفوع لا يكون سالباً.")]
    public decimal? PaidAmount { get; set; }

    public decimal? TotalUsd =>
        TotalAmount is decimal total
            ? Currency == "USD" ? total : CurrencyPerUsd is decimal rate && rate > 0 ? decimal.Round(total / rate, 2) : null
            : null;

    [StringLength(
        100,
        ErrorMessage = "الحد الأقصى لرقم فاتورة المورد 100 حرف.")]
    public string? SupplierInvoiceNumber { get; set; }

    [StringLength(
        1000,
        ErrorMessage = "الحد الأقصى للملاحظات 1000 حرف.")]
    public string? Notes { get; set; }

    [MinLength(1, ErrorMessage = "أضف منتجاً واحداً على الأقل.")]
    [MaxLength(200, ErrorMessage = "الحد الأقصى 200 بند.")]
    public List<PurchaseDraftLineModel> Lines { get; set; } = [];

    public decimal? TotalAmount =>
        Lines.Count > 0 && Lines.All(l => l.LineAmount.HasValue)
            ? Lines.Sum(l => l.LineAmount!.Value)
            : null;

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (SupplierId == Guid.Empty)
        {
            yield return new ValidationResult(
                "اختر مورداً صحيحاً.",
                [nameof(SupplierId)]);
        }

        if (InventoryLocationId == Guid.Empty)
        {
            yield return new ValidationResult(
                "اختر موقع استلام صحيحاً.",
                [nameof(InventoryLocationId)]);
        }

        if (Currency != "USD" && CurrencyPerUsd is null)
        {
            yield return new ValidationResult(
                "أدخل سعر عملة الفاتورة مقابل الدولار.",
                [nameof(CurrencyPerUsd)]);
        }

        if (CurrencyPerUsd is decimal perUsd && decimal.Round(perUsd, 6) != perUsd)
        {
            yield return new ValidationResult(
                "سعر العملة يدعم ست خانات عشرية كحد أقصى.",
                [nameof(CurrencyPerUsd)]);
        }

        if (!PaidInFull)
        {
            if (PaidAmount is null)
                yield return new ValidationResult("أدخل المبلغ المدفوع الآن، أو 0 إذا لم يُدفع شيء.", [nameof(PaidAmount)]);
            else if (decimal.Round(PaidAmount.Value, 4) != PaidAmount.Value)
                yield return new ValidationResult("المبلغ يدعم أربع خانات عشرية كحد أقصى.", [nameof(PaidAmount)]);
            else if (TotalAmount is decimal total && PaidAmount >= total)
                yield return new ValidationResult("المبلغ يساوي الإجمالي أو يزيد عليه؛ اختر «مدفوعة كاملة».", [nameof(PaidAmount)]);
        }

        if (InvoiceDate == DateOnly.MinValue
            || InvoiceDate == DateOnly.MaxValue)
        {
            yield return new ValidationResult(
                "اختر تاريخاً صحيحاً.",
                [nameof(InvoiceDate)]);
        }
    }
}

public sealed class PurchaseDraftLineModel : IValidatableObject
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

    [Required(ErrorMessage = "أدخل تكلفة الوحدة.")]
    [Range(
        typeof(decimal),
        "0",
        "1000000000",
        ErrorMessage = "التكلفة يجب أن تكون بين صفر و1,000,000,000.")]
    public decimal? UnitCost { get; set; }

    public decimal? LineAmount =>
        Quantity is >= 0.001m and <= 1_000_000_000m
        && UnitCost is >= 0m and <= 1_000_000_000m
            ? Quantity.Value * UnitCost.Value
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

        if (UnitCost.HasValue
            && decimal.Round(UnitCost.Value, 4) != UnitCost.Value)
        {
            yield return new ValidationResult(
                "التكلفة تدعم أربع خانات عشرية كحد أقصى.",
                [nameof(UnitCost)]);
        }
    }
}

public sealed record PurchaseStockItem(
    Guid ProductId,
    Guid InventoryLocationId,
    decimal Quantity);

public sealed record PurchaseStockPage(
    IReadOnlyList<PurchaseStockItem> Items);