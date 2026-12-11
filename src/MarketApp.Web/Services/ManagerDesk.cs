using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Branches;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.Stock;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.DTOs.Users;
using MarketApp.Domain.Enums;

namespace MarketApp.Web.Services;

// The branch manager's own work, read from the endpoints the branch already uses:
// his withdrawal requests, goods requests and closings in one list («طلباتي»), and the branch stock.
public static class ManagerDesk
{
    public sealed record Branch(Guid Id, string Name);

    public sealed record Request(string Kind, string Number, string Title, DateTime AtUtc, string Status, string Tone, string? Hint,
        WithdrawalDto? Withdrawal = null, GoodsRequestDto? Goods = null, DailyClosingDto? Closing = null)
    {
        public string Key => Kind + ":" + Number;
        public bool Waiting => Tone == "warn";
    }

    public static async Task<IReadOnlyList<Branch>> BranchesAsync(PortalApiClient api, string? key, CancellationToken ct)
    {
        var profile = await api.GetAsync<UserDetailsDto>(key, "api/auth/profile", ct);
        var branches = await api.AllAsync<BranchDto>(key, "api/branches?IsActive=true", ct);
        return branches.Where(b => profile.BranchIds.Contains(b.Id)).OrderBy(b => b.Name).Select(b => new Branch(b.Id, b.Name)).ToList();
    }

    public static async Task<List<Request>> RequestsAsync(PortalApiClient api, string? key, Guid branchId, CancellationToken ct)
    {
        var withdrawals = api.GetAsync<PagedResult<WithdrawalDto>>(key, $"api/branches/{branchId}/withdrawals?PageNumber=1&PageSize=50", ct);
        var goods = api.GetAsync<List<GoodsRequestDto>>(key, $"api/branches/{branchId}/goods-requests", ct);
        var closings = api.GetAsync<PagedResult<DailyClosingDto>>(key, $"api/branches/{branchId}/daily-closings?PageNumber=1&PageSize=20", ct);
        await Task.WhenAll(withdrawals, goods, closings);
        return (await withdrawals).Items.Select(Of)
            .Concat((await goods).Select(Of))
            .Concat((await closings).Items.Select(Of))
            .OrderByDescending(r => r.AtUtc).ToList();
    }

    public static Request Of(WithdrawalDto w)
    {
        var (status, tone) = w.Status switch
        {
            WithdrawalStatus.Pending => ("بانتظار المالك", "warn"),
            WithdrawalStatus.Approved when w.PaidFromDrawer && w.DailyClosingId is null => ("معتمد · يُصرف من الدرج", "info"),
            WithdrawalStatus.Approved => ("معتمد", "ok"),
            WithdrawalStatus.Rejected => ("مرفوض", "err"),
            _ => ("ملغى", "")
        };
        return new("سحب", w.Number, $"{(w.IsAdvance ? "سحب فوق الرصيد" : "سحب")} · {WaFormat.Sdg(w.Amount)}", w.RequestedAtUtc, status, tone, w.Note, Withdrawal: w);
    }

    public static Request Of(GoodsRequestDto g)
    {
        var (status, tone) = g.Status switch
        {
            "Open" => ("بانتظار المالك", "warn"),
            "Fulfilled" => ("شُحن", "info"),
            "Rejected" => ("مرفوض", "err"),
            _ => ("ملغى", "")
        };
        return new("طلب بضاعة", g.Number, "طلب بضاعة · " + WaFormat.Items(g.Lines.Count), g.CreatedAtUtc, status, tone, g.CloseReason ?? g.Note, Goods: g);
    }

    public static Request Of(DailyClosingDto c)
    {
        var (status, tone) = c.Status switch
        {
            DailyClosingStatus.Submitted => ("بانتظار المالك", "warn"),
            DailyClosingStatus.Confirmed => ("مؤكد", "ok"),
            _ => ("أُعيد للعدّ", "err")
        };
        var day = WaFormat.Date(DateOnly.FromDateTime(WaFormat.Local(c.Amounts.LastRecordAtUtc ?? c.SubmittedAtUtc)));
        return new("إقفال", c.Number, "إقفال " + day, c.SubmittedAtUtc, status, tone, c.ReturnReason ?? c.ConfirmationNote ?? c.ManagerNote, Closing: c);
    }

    // Shipments on their way to the branch, from the transfer list the manager already sees.
    public static async Task<List<StockTransferDto>> IncomingAsync(PortalApiClient api, string? key, IReadOnlyCollection<Guid> branchLocations, CancellationToken ct)
    {
        var page = await api.GetAsync<PagedResult<StockTransferDto>>(key, "api/stock-transfers?PageNumber=1&PageSize=100", ct);
        return page.Items.Where(t => t.Status == "InTransit" && branchLocations.Contains(t.DestinationLocationId)).OrderBy(t => t.ShippedAtUtc).ToList();
    }

    public static async Task<StockMatrixDto> StockAsync(PortalApiClient api, string? key, string filter, string search, CancellationToken ct) =>
        await api.GetAsync<StockMatrixDto>(key, $"api/stock/matrix?Filter={filter}&Search={Uri.EscapeDataString(search)}&PageNumber=1&PageSize=200", ct);
}
