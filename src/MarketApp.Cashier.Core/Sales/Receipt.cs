using MarketApp.Application.DTOs.Sales;
using MarketApp.Domain.Enums;

namespace MarketApp.Cashier.Core.Sales;

public sealed record ReceiptLine(string Name, string Sku, decimal Quantity, decimal Price, decimal Total);

/// <summary>What the 80mm receipt shows. Field names match the old WPF cashier so its queued offline sales still load.</summary>
public sealed record CashReceipt(string Number, string Branch, string Seller, DateTime SoldAtUtc,
    decimal Total, IReadOnlyList<ReceiptLine> Lines, bool Provisional)
{
    public string? OriginalReference { get; init; }
    /// <summary>A reprint is marked "نسخة" so it can't pass as a second original.</summary>
    public bool IsCopy { get; init; }
    public PaymentMethod? Method { get; init; }
    public decimal CashSdg { get; init; }
    public decimal BankakSdg { get; init; }
    public string? BankakReference { get; init; }
    /// <summary>A refund slip for a return: Number is the return number, ReturnOf the original invoice, Total the refund.</summary>
    public bool IsReturn { get; init; }
    public string? ReturnOf { get; init; }

    public static CashReceipt Posted(SaleDto sale, string branch, string seller) =>
        new(sale.Number, branch, seller, sale.SoldAtUtc, sale.Total,
            sale.Lines.GroupBy(l => new { l.ProductId, l.ProductName, l.Sku, l.SellingUnitPrice })
                .Select(g => new ReceiptLine(g.Key.ProductName, g.Key.Sku, g.Sum(l => l.Quantity),
                    g.Key.SellingUnitPrice, g.Sum(l => l.Total))).ToList(), false)
        {
            OriginalReference = sale.IsOffline && sale.Notes?.StartsWith("مرجع الإيصال المؤقت L-", StringComparison.Ordinal) == true ? sale.Notes["مرجع الإيصال المؤقت ".Length..] : null,
            Method = sale.PaymentMethod, CashSdg = sale.CashAmount, BankakSdg = sale.BankakAmount, BankakReference = sale.BankakReference
        };

    /// <summary>A provisional receipt for a sale kept on this PC until it syncs.</summary>
    public static CashReceipt ForQueuedSale(string number, string branch, string seller, DateTime soldAtUtc, Cart cart, PaymentDraft payment) =>
        new(number, branch, seller, soldAtUtc, cart.Total,
            cart.Lines.Select(l => new ReceiptLine(l.Product.Name, l.Product.Sku, l.Quantity, l.UnitPrice ?? 0, l.Total)).ToList(), true)
        {
            Method = payment.Method, CashSdg = payment.CashPart(cart.Total), BankakSdg = payment.BankakPart(cart.Total),
            BankakReference = payment.Method == PaymentMethod.Cash ? null : payment.BankakReference
        };

    public static string MethodLabel(PaymentMethod? method) => method switch
    {
        PaymentMethod.Cash => "نقدًا", PaymentMethod.Bankak => "بنكك", PaymentMethod.Mixed => "مختلط", _ => ""
    };
}
