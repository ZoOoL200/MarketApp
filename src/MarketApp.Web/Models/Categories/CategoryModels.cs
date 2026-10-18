using System.ComponentModel.DataAnnotations;

namespace MarketApp.Web.Models.Categories;

public sealed record CategoryDetails(Guid Id, string Name);

public sealed record SaveCategoryRequest(string Name);

public sealed class CategoryEditorModel
{
    [Required(ErrorMessage = "أدخل اسم التصنيف.")]
    [StringLength(
        100,
        ErrorMessage = "يجب ألا يتجاوز اسم التصنيف 100 حرف.")]
    public string Name { get; set; } = string.Empty;
}