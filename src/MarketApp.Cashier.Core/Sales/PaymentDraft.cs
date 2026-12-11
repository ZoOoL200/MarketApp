using MarketApp.Application.DTOs.Sales;
using MarketApp.Domain.Enums;

namespace MarketApp.Cashier.Core.Sales;

/// <summary>BR-FIN-07: Bankak is the default, one tap switches to cash; mixed splits a cash part, Bankak takes the rest.</summary>
public sealed class PaymentDraft
{
    public PaymentMethod Method { get; set; } = PaymentMethod.Bankak;
    /// <summary>Mixed only: the cash part in SDG.</summary>
    public decimal? CashAmount { get; set; }
    /// <summary>Optional Bankak transfer reference.</summary>
    public string? BankakReference { get; set; }

    public void Reset() { Method = PaymentMethod.Bankak; CashAmount = null; BankakReference = null; }

    public decimal CashPart(decimal total) => Method switch
    {
        PaymentMethod.Cash => total,
        PaymentMethod.Mixed => CashAmount ?? 0,
        _ => 0
    };

    public decimal BankakPart(decimal total) => total - CashPart(total);

    public string? Problem(decimal total)
    {
        if (Method == PaymentMethod.Mixed && (CashAmount is not decimal cash || cash <= 0 || cash >= total))
            return "في الدفع المختلط أدخل الجزء النقدي (أكبر من صفر وأقل من الإجمالي)";
        if (Method == PaymentMethod.Cash && !string.IsNullOrWhiteSpace(BankakReference))
            return "رقم عملية بنكك لا يُستخدم مع الدفع النقدي";
        if (BankakReference?.Trim().Length > 100) return "رقم عملية بنكك طويل جدًا";
        return null;
    }

    public SalePaymentDto ToDto(decimal total)
    {
        if (Problem(total) is string problem) throw new InvalidOperationException(problem);
        string? reference = Method == PaymentMethod.Cash || string.IsNullOrWhiteSpace(BankakReference) ? null : BankakReference.Trim();
        return new SalePaymentDto
        {
            Method = Method,
            CashAmount = Method == PaymentMethod.Mixed ? CashAmount : null,
            BankakReference = reference
        };
    }
}
