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
    /// <summary>Set on a return receipt: the number of the sale being returned.</summary>
    public string? ReturnOf { get; init; }
    /// <summary>Return receipts: the condition and the manager's note.</summary>
    public string? Note { get; init; }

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

    /// <summary>The receipt handed to the customer after a return: what came back and how much was refunded.</summary>
    public static CashReceipt ForReturn(ReturnDto result, SaleDto sale, string branch, string manager)
    {
        var original = sale.Lines.ToDictionary(l => l.Id);
        var lines = result.Lines.Select(l => (Line: original[l.SalesInvoiceLineId], l.Quantity, l.Refund))
            .GroupBy(x => new { x.Line.ProductId, x.Line.ProductName, x.Line.Sku, x.Line.SellingUnitPrice })
            .Select(g => new ReceiptLine(g.Key.ProductName, g.Key.Sku, g.Sum(x => x.Quantity), g.Key.SellingUnitPrice, g.Sum(x => x.Refund))).ToList();
        return new(result.Number, branch, manager, result.CreatedAtUtc, result.Refund, lines, false)
        {
            ReturnOf = sale.Number, Method = result.RefundMethod, Note = result.Reason,
            CashSdg = result.RefundMethod == PaymentMethod.Cash ? result.Refund : 0,
            BankakSdg = result.RefundMethod == PaymentMethod.Bankak ? result.Refund : 0
        };
    }

    public static string MethodLabel(PaymentMethod? method) => method switch
    {
        PaymentMethod.Cash => "نقدًا", PaymentMethod.Bankak => "بنكك", PaymentMethod.Mixed => "مختلط", _ => ""
    };
}
