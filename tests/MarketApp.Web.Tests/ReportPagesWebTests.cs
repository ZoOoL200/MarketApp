using System.Security.Claims;
using MarketApp.Application.DTOs.Branches;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Components.Pages.Reports;
using MarketApp.Web.Services;
namespace MarketApp.Web.Tests;

// Reports catalog (approved 2026-12-11): pages only read, show Sudan dates, and keep finance figures from managers.
public sealed partial class PortalWebTests
{
    private static readonly Guid ReportBranch = Guid.NewGuid();

    [Theory]
    [InlineData("FinanceManager", "reports/owner-net", true)]
    [InlineData("BranchManager", "reports/owner-net", false)]
    [InlineData("BranchManager", "reports/branches", true)]
    [InlineData("BranchManager", "reports/stock-cover", true)]
    [InlineData("BranchManager", "reports/stock-value", false)]
    [InlineData("Seller", "reports", false)]
    [InlineData("WarehouseOperator", "reports/closings", false)]
    public void Report_links_follow_roles(string role, string url, bool expected)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "Test"));
        Assert.Equal(expected, PortalNavigation.For(user).Any(x => x.Url == url));
    }

    [Fact]
    public void Old_report_addresses_still_open_the_merged_pages()
    {
        static IEnumerable<string> Routes(Type t) => t.GetCustomAttributes(typeof(Microsoft.AspNetCore.Components.RouteAttribute), false).Cast<Microsoft.AspNetCore.Components.RouteAttribute>().Select(r => r.Template);
        Assert.Contains("/finance-reports", Routes(typeof(OwnerNetReport)));
        Assert.Contains("/sales-reports", Routes(typeof(ProductReports)));
    }

    [Fact]
    public async Task Hub_shows_today_against_last_week_and_only_allowed_reports()
    {
        using var stub = new ApiStub { Respond = _ => new TodayCompareDto(WaFormat.Today(), [new(ReportBranch, "بحري", 150_000m, 100_000m)]) };
        var html = await RenderScope<ReportsHub>(stub, ["BranchManager"]);
        Assert.Contains("بحري", html); Assert.Contains("150,000", html); Assert.Contains("▲ 50٪", html);
        Assert.Contains("أداء الفروع", html); Assert.DoesNotContain("صافي ربح المالك", html); Assert.DoesNotContain("قيمة المخزون", html);
        Assert.Equal("/api/reports/today", Assert.Single(stub.Requests).Path);
    }

    [Theory][InlineData(true)][InlineData(false)]
    public async Task Owner_net_shows_the_formula_and_whether_the_month_is_closed(bool final)
    {
        var dto = new OwnerNetDto(DateTime.UtcNow.AddDays(-10), DateTime.UtcNow, DateTime.UtcNow, 40m, 0.4m, 0m, 80m, 26.6666m, 53.3334m, 70m, 23.3334m, 0m, 0m, 0,
            final, final ? DateTime.UtcNow : null, [new(ReportBranch, "بحري", 40m, 0.4m, 80m, 26.6666m, 53.3334m)]);
        using var stub = new ApiStub { Respond = r => { Assert.Equal(HttpMethod.Get, r.Method); return dto; } };
        var html = await RenderScope<OwnerNetReport>(stub, ["FinanceManager"]);
        Assert.Contains("صافي ربح المالك", html); Assert.Contains("23.33", html); Assert.Contains("53.33", html);
        Assert.Equal(final, html.Contains("نهائي — الشهر مُقفل")); Assert.Equal(!final, html.Contains("تقديري"));
        Assert.StartsWith("/api/reports/owner-net?fromUtc=", Assert.Single(stub.Requests).Path);
    }

    [Fact]
    public async Task Branch_performance_hides_owner_margin_from_managers()
    {
        var row = new BranchPerformanceRow(ReportBranch, "بحري", 3, 300m, 0m, 300m, 120m, 10m, 110m, 36.6666m, 73.3334m, 200m, 100m, null);
        using var stub = new ApiStub { Respond = _ => new BranchPerformanceDto(DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, false, [row], row) };
        var html = await RenderScope<BranchPerformanceReport>(stub, ["BranchManager"]);
        Assert.Contains("بحري", html); Assert.Contains(">110<", html); Assert.Contains("36.67", html); Assert.Contains("▲ 10٪", html);
        Assert.DoesNotContain("هامش المالك", html);
        Assert.Contains("compare=true", Assert.Single(stub.Requests).Path);
    }

    [Fact]
    public async Task Stock_cover_for_a_manager_starts_on_his_branch()
    {
        using var stub = new ApiStub { Respond = r => r.RequestUri!.AbsolutePath == "/api/branches"
            ? new MarketApp.Application.Common.PagedResult<BranchDto>([new BranchDto(ReportBranch, "بحري", "BH", null, null, true)], 1, 1, 100)
            : new StockCoverDto(DateTime.UtcNow, 30, 14, [new(Guid.NewGuid(), "مساحات", "WP-1", ReportBranch, "بحري", 2m, 30m, 1m, 2m, 12m, 8m, "حرج")], 1) };
        var html = await RenderScope<StockCoverReport>(stub, ["BranchManager"]);
        Assert.Contains("مساحات", html); Assert.Contains("حرج", html);
        Assert.Contains($"branchId={ReportBranch}", stub.Requests[^1].Path);
    }

    [Fact]
    public async Task Closings_report_flags_late_branches()
    {
        using var stub = new ApiStub { Respond = r => r.RequestUri!.AbsolutePath == "/api/finance/branch-choices"
            ? new MarketApp.Application.Common.PagedResult<BranchDto>([new BranchDto(ReportBranch, "بحري", "BH", null, null, true)], 1, 1, 100)
            : new ClosingReportDto(DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, [new(ReportBranch, "بحري", 0, 0, 0, 0, 0, null, true)], []) };
        var html = await RenderScope<ClosingsReport>(stub, ["FinanceManager"]);
        Assert.Contains("لم يُقفل حتى الآن", html); Assert.Contains("لا إقفالات في هذه الفترة", html);
    }

    [Fact]
    public void Sudan_period_sends_Sudan_midnights_and_an_exclusive_end()
    {
        var p = SudanPeriod.Preset("month", new DateOnly(2026, 12, 11));
        Assert.Equal(new DateTime(2026, 11, 30, 22, 0, 0, DateTimeKind.Utc), p.FromUtc);
        Assert.Equal(new DateTime(2026, 12, 11, 22, 0, 0, DateTimeKind.Utc), p.ToUtc);
        Assert.Equal(new DateOnly(2026, 12, 6), SudanPeriod.Preset("week", new DateOnly(2026, 12, 11)).From); // Sunday
    }

    [Fact]
    public void Excel_sheet_is_right_to_left_with_numbers_kept_as_numbers()
    {
        var bytes = ReportExcel.Build("أداء الفروع", ["الفترة: اليوم"], [new("الفرع", false), new("الصافي")], [["بحري", 110.5m]]);
        using var book = new ClosedXML.Excel.XLWorkbook(new MemoryStream(bytes));
        var sheet = book.Worksheet(1);
        Assert.True(sheet.RightToLeft);
        var cell = sheet.CellsUsed().First(c => c.GetString() == "بحري").CellRight();
        Assert.Equal(110.5, cell.GetDouble());
    }
}
