using System.ComponentModel.DataAnnotations;

namespace MarketApp.Web.Models.InventoryLocations;

public sealed record InventoryLocationItem(
    Guid Id,
    string Name,
    string Code,
    Guid? BranchId,
    string? BranchName,
    bool IsActive);

public sealed record InventoryLocationPage(
    IReadOnlyList<InventoryLocationItem> Items,
    int TotalCount,
    int PageNumber,
    int PageSize)
{
    public int TotalPages =>
        PageSize > 0
            ? (int)Math.Ceiling(TotalCount / (double)PageSize)
            : 0;
}

public sealed record SaveInventoryLocationRequest(
    string Name,
    string Code,
    bool IsActive);

public sealed record CreateInventoryLocationRequest(
    string Name,
    string Code,
    bool IsActive,
    Guid? BranchId);

public sealed class InventoryLocationEditorModel
{
    [Required(ErrorMessage = "أدخل اسم الموقع.")]
    [StringLength(
        100,
        ErrorMessage = "الحد الأقصى لاسم الموقع 100 حرف.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "أدخل رمز الموقع.")]
    [StringLength(
        32,
        ErrorMessage = "الحد الأقصى لرمز الموقع 32 حرفاً.")]
    public string Code { get; set; } = string.Empty;

    public Guid? BranchId { get; set; }

    public bool IsActive { get; set; } = true;
}