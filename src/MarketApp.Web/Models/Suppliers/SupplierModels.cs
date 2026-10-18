using System.ComponentModel.DataAnnotations;

namespace MarketApp.Web.Models.Suppliers;

public sealed record SupplierItem(
    Guid Id,
    string Name,
    string Code,
    string? Phone,
    string? Email,
    string? Address,
    bool IsActive);

public sealed record SupplierPage(
    IReadOnlyList<SupplierItem> Items,
    int TotalCount,
    int PageNumber,
    int PageSize)
{
    public int TotalPages =>
        PageSize > 0
            ? (int)Math.Ceiling(TotalCount / (double)PageSize)
            : 0;
}

public sealed record SaveSupplierRequest(
    string Name,
    string Code,
    string? Phone,
    string? Email,
    string? Address,
    bool IsActive);

public sealed class SupplierEditorModel
{
    [Required(ErrorMessage = "أدخل اسم المورد.")]
    [StringLength(
        150,
        ErrorMessage = "الحد الأقصى لاسم المورد 150 حرفاً.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "أدخل رمز المورد.")]
    [StringLength(
        32,
        ErrorMessage = "الحد الأقصى لرمز المورد 32 حرفاً.")]
    public string Code { get; set; } = string.Empty;

    [StringLength(
        30,
        ErrorMessage = "الحد الأقصى لرقم الهاتف 30 حرفاً.")]
    public string? Phone { get; set; }

    [EmailAddress(ErrorMessage = "أدخل بريداً إلكترونياً صحيحاً.")]
    [StringLength(
        254,
        ErrorMessage = "الحد الأقصى للبريد الإلكتروني 254 حرفاً.")]
    public string? Email { get; set; }

    [StringLength(
        300,
        ErrorMessage = "الحد الأقصى للعنوان 300 حرف.")]
    public string? Address { get; set; }

    public bool IsActive { get; set; } = true;
}