using System.Text.Json;

namespace MarketApp.Web.Services;

// Reads audit events the way the design shows them: «اعتمد طلب سحب», a category tag and «قبل ← بعد».
public static class AuditLabels
{
    public sealed record Category(string Key, string Label, string[] Types);

    public static readonly Category[] Categories =
    [
        new("approvals", "الموافقات", ["WithdrawalRequest", "GoodsRequest", "BranchRequest", "PendingOfflineSale"]),
        new("pricing", "الأسعار والصرف", ["ExchangeRate", "BranchProductPrice", "BulkPriceChange", "UsdPricingActivation", "PurchaseCurrency"]),
        new("stock", "المخزون", ["StockTransfer", "StockAdjustment", "Product", "Category", "InventoryLocation", "ProductPhoto"]),
        new("users", "المستخدمون", ["ApplicationUser", "ApplicationUserBranch", "IdentityUserRole", "IdentityRole", "Branch"]),
        new("finance", "المالية", ["DailyClosing", "PurchaseInvoice", "PurchaseCorrection", "SupplierPayment", "Supplier", "BranchExpense", "StakeholderExpense", "ManagerLedgerEntry", "HeldCashMovement", "SalesInvoice", "SalesReturn"])
    ];

    private static readonly Dictionary<string, string> Nouns = new(StringComparer.Ordinal)
    {
        ["WithdrawalRequest"] = "طلب سحب", ["GoodsRequest"] = "طلب بضاعة", ["BranchRequest"] = "طلب فرع", ["PendingOfflineSale"] = "بيعاً دون اتصال معلّقاً",
        ["ExchangeRate"] = "سعر صرف", ["BranchProductPrice"] = "سعر فرع", ["BulkPriceChange"] = "تعديل أسعار جماعي", ["UsdPricingActivation"] = "التسعير بالدولار",
        ["PurchaseCurrency"] = "عملة شراء", ["StockTransfer"] = "تحويلاً", ["StockAdjustment"] = "تسوية مخزون", ["Product"] = "صنفاً", ["Category"] = "تصنيفاً",
        ["InventoryLocation"] = "موقع مخزون", ["ProductPhoto"] = "صورة صنف", ["ApplicationUser"] = "حساب مستخدم", ["ApplicationUserBranch"] = "تعيين فرع لمستخدم",
        ["IdentityUserRole"] = "صلاحية مستخدم", ["IdentityRole"] = "دوراً", ["Branch"] = "فرعاً", ["DailyClosing"] = "إقفالاً", ["PurchaseInvoice"] = "فاتورة شراء",
        ["PurchaseCorrection"] = "تصحيح شراء", ["SupplierPayment"] = "دفعة مورّد", ["Supplier"] = "مورّداً", ["BranchExpense"] = "مصروف فرع",
        ["StakeholderExpense"] = "مصروف المالك", ["ManagerLedgerEntry"] = "قيداً في حساب المدير", ["HeldCashMovement"] = "حركة أمانة", ["SalesInvoice"] = "فاتورة بيع",
        ["SalesReturn"] = "مرتجعاً"
    };

    public static string CategoryOf(string entityType) =>
        Categories.FirstOrDefault(c => c.Types.Contains(entityType))?.Label ?? "أخرى";

    public static string Operation(string entityType, string action)
    {
        var noun = Nouns.GetValueOrDefault(entityType, entityType);
        return action switch
        {
            "Added" => $"أنشأ {noun}",
            "Modified" => $"عدّل {noun}",
            "Deleted" => $"حذف {noun}",
            "Denied" => "رُفض طلب غير مسموح",
            "LoginSucceeded" => "دخول ناجح",
            "PasswordReset" => "كلمة مرور مؤقتة من المسؤول",
            "PasswordChanged" => "غيّر كلمة مروره",
            "LoginFailed" => "محاولة دخول فاشلة",
            "ClosingOverdue" => "فرع لم يقفل يومه",
            "RegisterOffline" => "كاشير الفرع غير متصل منذ أكثر من يوم",
            _ => $"{action} · {noun}"
        };
    }

    // Fields that tell the story best, in order; the first one with a recorded before or after wins.
    private static readonly string[] Story = ["Status", "SdgPerUsd", "MinimumUsd", "BaselineUsd", "MinimumSellingPrice", "BaselineUnitPrice", "IsActive", "Amount", "AmountSdg", "Quantity", "QuantityChange", "CountedCash", "Total"];

    public static (string? Before, string? After) Change(string changesJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(changesJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return (null, null);
            foreach (var key in Story)
            {
                if (!doc.RootElement.TryGetProperty(key, out var change) || change.ValueKind != JsonValueKind.Object) continue;
                if (!change.TryGetProperty("before", out var before) && !change.TryGetProperty("after", out _)) continue;
                change.TryGetProperty("after", out var after);
                // Enum states are stored as numbers whose meaning depends on the record; tell the story with another field.
                if (key == "Status" && (before.ValueKind == JsonValueKind.Number || after.ValueKind == JsonValueKind.Number)) continue;
                return (Show(key, before), Show(key, after));
            }
        }
        catch (JsonException) { }
        return (null, null);
    }

    private static string? Show(string key, JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => null,
        JsonValueKind.True => key == "IsActive" ? "نشط" : "نعم",
        JsonValueKind.False => key == "IsActive" ? "موقوف" : "لا",
        JsonValueKind.Number when value.TryGetDecimal(out var n) => key.EndsWith("Usd") && !key.StartsWith("Sdg") ? WaFormat.Usd(n) : WaFormat.Amount(n),
        JsonValueKind.String => Status(value.GetString()!),
        _ => value.ToString()
    };

    private static string Status(string raw) => raw switch
    {
        "Pending" or "Submitted" or "Open" => "بانتظار الموافقة",
        "Approved" or "Confirmed" => "معتمد",
        "Rejected" => "مرفوض",
        "Returned" => "مُرجع",
        "Draft" => "مسودة",
        "InTransit" => "في الطريق",
        "Received" => "مستلم",
        "Cancelled" => "ملغى",
        "Fulfilled" => "منفّذ",
        _ => raw.Length > 40 ? raw[..40] + "…" : raw
    };
}
