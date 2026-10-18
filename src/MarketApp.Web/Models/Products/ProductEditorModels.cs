using System.ComponentModel.DataAnnotations;

namespace MarketApp.Web.Models.Products;

public sealed record CategoryItem(
    Guid Id,
    string Name);

public sealed record SaveProductRequest(
    string Name,
    string Sku,
    Guid CategoryId,
    bool IsActive);

public sealed class ProductEditorModel
{
    [Required(ErrorMessage = "أدخل اسم المنتج.")]
    [StringLength(
        200,
        ErrorMessage = "اسم المنتج يجب ألا يتجاوز 200 حرف.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "أدخل رمز المنتج.")]
    [StringLength(
        64,
        ErrorMessage = "رمز المنتج يجب ألا يتجاوز 64 حرفاً.")]
    public string Sku { get; set; } = string.Empty;

    [Required(ErrorMessage = "اختر تصنيف المنتج.")]
    public Guid? CategoryId { get; set; }

    public bool IsActive { get; set; } = true;
}