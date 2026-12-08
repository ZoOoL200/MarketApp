using MarketApp.Application.DTOs.Sales;
using MarketApp.Cashier.Core.Sales;
using MarketApp.Cashier.Core.ViewModels;
using MarketApp.Domain.Enums;

namespace MarketApp.Cashier.Core.Tests;

public sealed class ReturnReceiptTests
{
    [Fact]
    public void Return_receipt_shows_only_what_came_back_and_the_refund()
    {
        Guid charger = Guid.NewGuid(), cable = Guid.NewGuid(), l1 = Guid.NewGuid(), l2 = Guid.NewGuid();
        var sale = new SaleDto(Guid.NewGuid(), "BR-001-20261208-0002", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            DateTime.UtcNow, DateTime.UtcNow, null, 9_000,
            [new SaleLineDto(l1, charger, "شاحن", "CH-1", 2, 3_000, 6_000), new SaleLineDto(l2, cable, "كابل", "CB-1", 1, 3_000, 3_000)]);
        var result = new ReturnDto(Guid.NewGuid(), "BR-001-20261208-R001", Guid.NewGuid(), sale.Id, Guid.NewGuid(), DateTime.UtcNow,
            "مرتجع معيب · لا يشحن", 3_000, [new ReturnLineDto(l1, 1, false, 3_000)]) { RefundMethod = PaymentMethod.Cash };

        var receipt = CashReceipt.ForReturn(result, sale, "فرع الخرطوم", "أحمد");
        var preview = new ReceiptPreview(receipt);

        Assert.Equal("BR-001-20261208-R001", receipt.Number);
        Assert.Equal("BR-001-20261208-0002", preview.ReturnOf);
        var line = Assert.Single(receipt.Lines);
        Assert.Equal(("شاحن", 1m, 3_000m), (line.Name, line.Quantity, line.Total));
        Assert.Equal(3_000, receipt.Total);
        Assert.Equal("إيصال مرتجع", preview.Title);
        Assert.Equal("المبلغ المردود", preview.TotalLabel);
        Assert.Equal("نقدًا", preview.Method);
        Assert.Equal("مرتجع معيب · لا يشحن", preview.Note);
    }
}
