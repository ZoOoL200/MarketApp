using System.ComponentModel.DataAnnotations;

namespace MarketApp.Web.Models.Branches;

public sealed record BranchItem(
    Guid Id,
    string Name,
    string Code,
    string? Address,
    string? Phone,
    bool IsActive);

public sealed record BranchPage(
    IReadOnlyList<BranchItem> Items,
    int TotalCount,
    int PageNumber,
    int PageSize)
{
    public int TotalPages =>
        PageSize > 0
            ? (int)Math.Ceiling(TotalCount / (double)PageSize)
            : 0;
}

public sealed record SaveBranchRequest(
    string Name,
    string Code,
    string? Address,
    string? Phone,
    bool IsActive);

public sealed class BranchEditorModel
{
    [Required(ErrorMessage = "أدخل اسم الفرع.")]
    [StringLength(
        100,
        ErrorMessage = "الحد الأقصى لاسم الفرع 100 حرف.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "أدخل رمز الفرع.")]
    [StringLength(
        32,
        ErrorMessage = "الحد الأقصى لرمز الفرع 32 حرفاً.")]
    public string Code { get; set; } = string.Empty;

    [StringLength(
        300,
        ErrorMessage = "الحد الأقصى للعنوان 300 حرف.")]
    public string? Address { get; set; }

    [StringLength(
        30,
        ErrorMessage = "الحد الأقصى لرقم الهاتف 30 حرفاً.")]
    public string? Phone { get; set; }

    public bool IsActive { get; set; } = true;
} 