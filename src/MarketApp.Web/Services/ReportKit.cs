using ClosedXML.Excel;
using MarketApp.Application.Services;
namespace MarketApp.Web.Services;

// Reports catalog (approved 2026-12-11): periods are Sudan business days (D3); exports are built here from the
// rows the API already returned, so a role never exports a column it cannot see (D2).
public readonly record struct SudanPeriod(DateOnly From, DateOnly To, string Label)
{
    private static DateTime Start(DateOnly day) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), SaleReceiptNumber.BranchZone);
    public DateTime FromUtc => Start(From);
    // The end day is included, so the instant sent is the next day's start.
    public DateTime ToUtc => Start(To.AddDays(1));
    public string Query => $"fromUtc={Uri.EscapeDataString(FromUtc.ToString("O"))}&toUtc={Uri.EscapeDataString(ToUtc.ToString("O"))}";
    public string Text => From == To ? WaFormat.Date(From) : $"من {WaFormat.Date(From)} إلى {WaFormat.Date(To)}";

    public static SudanPeriod Preset(string key, DateOnly? today = null)
    {
        var t = today ?? WaFormat.Today();
        var weekStart = t.AddDays(-(int)t.DayOfWeek); // the Sudanese work week starts on Sunday
        var month = new DateOnly(t.Year, t.Month, 1);
        return key switch
        {
            "yesterday" => new(t.AddDays(-1), t.AddDays(-1), "أمس"),
            "week" => new(weekStart, t, "هذا الأسبوع"),
            "month" => new(month, t, "هذا الشهر"),
            "last-month" => new(month.AddMonths(-1), month.AddDays(-1), "الشهر الماضي"),
            "year" => new(new DateOnly(t.Year, 1, 1), t, "هذه السنة"),
            _ => new(t, t, "اليوم")
        };
    }
    public static readonly (string Key, string Label)[] Presets =
        [("today", "اليوم"), ("yesterday", "أمس"), ("week", "هذا الأسبوع"), ("month", "هذا الشهر"), ("last-month", "الشهر الماضي"), ("year", "هذه السنة")];
}

public sealed record ReportColumn(string Header, bool Number = true);

public static class ReportExcel
{
    // One right-to-left sheet: title, the filters used, the header row, then the rows. Numbers stay numbers.
    public static byte[] Build(string title, IEnumerable<string> filters, IReadOnlyList<ReportColumn> columns, IEnumerable<object?[]> rows)
    {
        using var book = new XLWorkbook();
        var sheet = book.Worksheets.Add(SheetName(title));
        sheet.RightToLeft = true;
        sheet.Style.Font.FontName = "Arial";
        var r = 1;
        sheet.Cell(r, 1).Value = "ود الاستاذ — " + title; sheet.Cell(r, 1).Style.Font.Bold = true; sheet.Cell(r, 1).Style.Font.FontSize = 14; r++;
        foreach (var f in filters) sheet.Cell(r++, 1).Value = f;
        sheet.Cell(r++, 1).Value = "وقت الاستخراج: " + WaFormat.Local(DateTime.UtcNow).ToString("dd/MM/yyyy HH:mm") + " (توقيت السودان)";
        r++;
        for (var c = 0; c < columns.Count; c++)
        {
            var cell = sheet.Cell(r, c + 1); cell.Value = columns[c].Header;
            cell.Style.Font.Bold = true; cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EEEA");
        }
        var header = r++;
        foreach (var row in rows)
        {
            for (var c = 0; c < columns.Count && c < row.Length; c++)
            {
                var cell = sheet.Cell(r, c + 1);
                switch (row[c])
                {
                    case null: break;
                    case decimal d: cell.Value = d; cell.Style.NumberFormat.Format = "#,##0.00"; break;
                    case int i: cell.Value = i; break;
                    case DateTime dt: cell.Value = WaFormat.Local(dt); cell.Style.DateFormat.Format = "dd/MM/yyyy HH:mm"; break;
                    case DateOnly day: cell.Value = day.ToDateTime(TimeOnly.MinValue); cell.Style.DateFormat.Format = "dd/MM/yyyy"; break;
                    default: cell.Value = row[c]!.ToString(); break;
                }
            }
            r++;
        }
        if (r > header + 1) sheet.Range(header, 1, r - 1, columns.Count).SetAutoFilter();
        sheet.SheetView.FreezeRows(header);
        sheet.Columns(1, columns.Count).AdjustToContents(header, r);
        using var stream = new MemoryStream();
        book.SaveAs(stream);
        return stream.ToArray();
    }

    private static string SheetName(string title)
    {
        var clean = new string(title.Where(ch => ch is not ('\\' or '/' or '?' or '*' or '[' or ']' or ':')).ToArray());
        return clean.Length > 31 ? clean[..31] : clean.Length == 0 ? "تقرير" : clean;
    }

    public static string FileName(string title) => $"{title} {WaFormat.Today():yyyy-MM-dd}.xlsx";
}

public static class ReportBranches
{
    // Finance picks any branch; a branch manager only assigned branches; other roles get no branch filter.
    public static async Task<List<MarketApp.Application.DTOs.Branches.BranchDto>> LoadAsync(PortalApiClient api, string? key, System.Security.Claims.ClaimsPrincipal user, CancellationToken ct) =>
        user.IsInRole("FinanceManager") ? await api.AllAsync<MarketApp.Application.DTOs.Branches.BranchDto>(key, "api/finance/branch-choices", ct)
        : user.IsInRole("BranchManager") ? await api.AllAsync<MarketApp.Application.DTOs.Branches.BranchDto>(key, "api/branches", ct)
        : [];
}
