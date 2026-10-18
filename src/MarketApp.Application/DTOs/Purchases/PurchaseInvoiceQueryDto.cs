using System.ComponentModel.DataAnnotations;

namespace MarketApp.Application.DTOs.Purchases;

public class PurchaseInvoiceQueryDto
{
    [Range(1, int.MaxValue)]
    public int PageNumber { get; set; } = 1;

    [Range(1, 200)]
    public int PageSize { get; set; } = 20;

    [StringLength(200)]
    public string? Search { get; set; }

    [RegularExpression("^(Draft|Posted)$")]
    public string? Status { get; set; }
}