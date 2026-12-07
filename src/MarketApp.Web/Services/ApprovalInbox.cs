using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Branches;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Domain.Enums;

namespace MarketApp.Web.Services;

// Everything waiting for the owner's (finance) decision, read from the existing API endpoints.
public sealed class ApprovalInbox
{
    public const string Withdrawal = "wd", Closing = "close", GoodsRequest = "req", Transfer = "trf", Purchase = "pur";

    public static readonly (string Kind, string Label)[] Kinds =
        [(Withdrawal, "السحوبات"), (Closing, "الإقفالات"), (GoodsRequest, "طلبات البضاعة"), (Transfer, "التحويلات"), (Purchase, "المشتريات")];

    public static string TypeLabel(string kind) => kind switch
    {
        Withdrawal => "سحب", Closing => "إقفال", GoodsRequest => "طلب بضاعة", Transfer => "تحويل", Purchase => "فاتورة شراء", _ => kind
    };

    public sealed record Item(string Kind, Guid Id, string Number, Guid? BranchId, string BranchName, string Title,
        string Sub, DateTime AtUtc, string AmountText, string Tone, object Source);

    public List<Item> Items { get; } = [];
    public List<string> Failed { get; } = [];
    public Dictionary<Guid, BranchDto> Branches { get; private set; } = [];
    public Dictionary<Guid, string> People { get; } = [];

    public string Branch(Guid id) => Branches.TryGetValue(id, out var b) ? "فرع " + b.Name : "فرع غير معروف";
    public string Person(Guid id) => People.TryGetValue(id, out var n) ? n : "مدير الفرع";

    public static async Task<ApprovalInbox> LoadAsync(PortalApiClient api, string? key, CancellationToken ct)
    {
        var inbox = new ApprovalInbox();
        inbox.Branches = (await api.AllAsync<BranchDto>(key, "api/branches", ct)).ToDictionary(b => b.Id);

        var withdrawals = await inbox.Try("السحوبات", () => api.GetAsync<PagedResult<WithdrawalDto>>(key, $"api/withdrawals?Status={(int)WithdrawalStatus.Pending}&PageSize=100", ct));
        var closings = await inbox.Try("الإقفالات", () => api.GetAsync<PagedResult<DailyClosingDto>>(key, $"api/daily-closings?Status={(int)DailyClosingStatus.Submitted}&PageSize=100", ct));
        var requests = await inbox.Try("طلبات البضاعة", () => api.GetAsync<List<GoodsRequestDto>>(key, "api/goods-requests?status=Open", ct));
        var transfers = await inbox.Try("التحويلات", () => api.GetAsync<PagedResult<TransferReviewRow>>(key, "api/transfer-reviews/finance", ct));
        var purchases = await inbox.Try("المشتريات", () => api.GetAsync<PagedResult<PurchaseCostSummary>>(key, "api/finance/purchase-costs?PendingOnly=true&PageSize=100", ct));

        // Names of the managers who asked: the staff list of each branch involved.
        var branchIds = (withdrawals?.Items.Select(w => w.BranchId) ?? []).Concat(closings?.Items.Select(c => c.BranchId) ?? []).Distinct();
        foreach (var branchId in branchIds)
        {
            try
            {
                foreach (var person in await api.GetAsync<List<Application.Interfaces.Services.StaffLookupDto>>(key, $"api/branches/{branchId}/staff", ct))
                    inbox.People[person.Id] = person.FullName;
            }
            catch (Exception e) when (e is HttpRequestException { StatusCode: not System.Net.HttpStatusCode.Unauthorized } or PortalApiException or System.Text.Json.JsonException) { }
        }

        foreach (var w in withdrawals?.Items ?? [])
        {
            var advance = w.AvailableBeforeSdg is decimal available && w.Amount > available;
            inbox.Items.Add(new(Withdrawal, w.Id, w.Number, w.BranchId, inbox.Branch(w.BranchId), w.Note,
                $"{inbox.Branch(w.BranchId)} · {inbox.Person(w.ManagerUserId)} · {WaFormat.When(w.RequestedAtUtc)}",
                w.RequestedAtUtc, WaFormat.Sdg(w.Amount), advance ? "warn" : "", w));
        }
        foreach (var c in closings?.Items ?? [])
        {
            var (text, tone) = c.CashDifference switch
            {
                < 0 => ($"عجز {WaFormat.Sdg(-c.CashDifference)}", "err"),
                > 0 => ($"زيادة {WaFormat.Sdg(c.CashDifference)}", "info"),
                _ => ("مطابق", "ok")
            };
            inbox.Items.Add(new(Closing, c.Id, c.Number, c.BranchId, inbox.Branch(c.BranchId), $"إقفال {WaFormat.Date(WaFormat.Today(c.SubmittedAtUtc))}",
                $"{inbox.Branch(c.BranchId)} · {WaFormat.When(c.SubmittedAtUtc)}", c.SubmittedAtUtc, text, tone, c));
        }
        foreach (var r in requests ?? [])
        {
            var units = r.Lines.Sum(l => l.Quantity);
            inbox.Items.Add(new(GoodsRequest, r.Id, r.Number, r.BranchId, "فرع " + r.BranchName, "طلب بضاعة",
                $"فرع {r.BranchName} · {WaFormat.When(r.CreatedAtUtc)}", r.CreatedAtUtc,
                $"{WaFormat.Items(r.Lines.Count)} · {WaFormat.Quantity(units)} وحدة", "", r));
        }
        foreach (var t in transfers?.Items ?? [])
            inbox.Items.Add(new(Transfer, t.Id, t.Number, null, t.Destination, $"تحويل إلى {t.FinalDestination ?? t.Destination}",
                $"من {t.Source}", DateTime.MinValue, WaFormat.Items(t.Lines.Count), "", t));
        foreach (var p in purchases?.Items ?? [])
            inbox.Items.Add(new(Purchase, p.Id, p.Number, null, "المشتريات", $"فاتورة شراء · {p.SupplierName}",
                $"المشتريات · {WaFormat.Date(p.InvoiceDate)}", p.InvoiceDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                "≈ " + WaFormat.Usd(p.TotalUsd), "", p));

        // Money first: withdrawals and closings, newest first; then stock and purchases.
        inbox.Items.Sort((a, b) =>
        {
            var order = Array.FindIndex(Kinds, k => k.Kind == a.Kind).CompareTo(Array.FindIndex(Kinds, k => k.Kind == b.Kind));
            return order != 0 ? order : b.AtUtc.CompareTo(a.AtUtc);
        });
        return inbox;
    }

    private async Task<T?> Try<T>(string label, Func<Task<T>> read) where T : class
    {
        try { return await read(); }
        catch (Exception e) when (e is HttpRequestException { StatusCode: not System.Net.HttpStatusCode.Unauthorized } or PortalApiException or System.Text.Json.JsonException)
        {
            Failed.Add(label);
            return null;
        }
    }
}
