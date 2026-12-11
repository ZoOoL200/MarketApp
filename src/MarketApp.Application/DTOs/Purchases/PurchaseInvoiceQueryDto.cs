using System.ComponentModel.DataAnnotations;

namespace MarketApp.Application.DTOs.Purchases;

public class PurchaseInvoiceQueryDto
{
    [Range(1, int.MaxValue)]
    public int PageNumber { get; set; } = 1;

    [Range(1, 200)]
    public int PageSize { get; set; } = 20;

    public bool CentralOnly { get; set; }
    [StringLength(200)]
    public string? Search { get; set; }

    [RegularExpression("^(Draft|Posted|Received|PartiallyReceived|Receivable)$")]
    public string? Status { get; set; }
}