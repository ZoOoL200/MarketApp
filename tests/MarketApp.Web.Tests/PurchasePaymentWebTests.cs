using System.ComponentModel.DataAnnotations;
using MarketApp.Web.Models.Purchases;
namespace MarketApp.Web.Tests;

// Approved 2026-12-11: a purchase is «مدفوعة كاملة» by default; otherwise the amount paid now is required and below the total.
public sealed class PurchasePaymentWebTests
{
    private static List<string> Errors(PurchaseDraftModel m)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(m, new ValidationContext(m), results, true);
        return results.Select(r => r.ErrorMessage ?? "").ToList();
    }
    private static PurchaseDraftModel Draft() => new()
    {
        SupplierId = Guid.NewGuid(), InventoryLocationId = Guid.NewGuid(), InvoiceDate = new DateOnly(2026, 12, 11),
        Lines = [new PurchaseDraftLineModel { ProductId = Guid.NewGuid(), Quantity = 2, UnitCost = 50 }]
    };

    [Fact]
    public void Paid_in_full_is_the_default_and_needs_no_amount()
    {
        var m = Draft();
        Assert.True(m.PaidInFull);
        Assert.Empty(Errors(m));
    }

    [Theory]
    [InlineData(null, "أدخل المبلغ المدفوع")]
    [InlineData(100.0, "اختر «مدفوعة كاملة»")]
    [InlineData(0.0, null)]
    [InlineData(40.0, null)]
    public void Partly_paid_needs_an_amount_below_the_total(double? paid, string? error)
    {
        var m = Draft(); m.PaidInFull = false; m.PaidAmount = (decimal?)paid;
        var errors = Errors(m);
        if (error is null) Assert.Empty(errors); else Assert.Contains(errors, e => e.Contains(error));
    }
}
