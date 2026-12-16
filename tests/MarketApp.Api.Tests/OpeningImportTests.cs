using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClosedXML.Excel;
using MarketApp.Infrastructure.OpeningImport;
namespace MarketApp.Api.Tests;

// Phase 9: the opening workbook template and its read-only dry run.
public sealed partial class SalesApiTests
{
    private static byte[] Workbook(Action<IXLWorksheet> cats, Action<IXLWorksheet> prods, Action<IXLWorksheet> prices, Action<IXLWorksheet> stock)
    {
        using var book = new XLWorkbook();
        void Sheet(string name, string[] headers, Action<IXLWorksheet> fill)
        {
            var s = book.AddWorksheet(name);
            for (var i = 0; i < headers.Length; i++) s.Cell(1, i + 1).Value = headers[i];
            fill(s);
        }
        Sheet(OpeningWorkbook.Categories, OpeningWorkbook.CategoryHeaders, cats);
        Sheet(OpeningWorkbook.Products, OpeningWorkbook.ProductHeaders, prods);
        Sheet(OpeningWorkbook.Prices, OpeningWorkbook.PriceHeaders, prices);
        Sheet(OpeningWorkbook.Stock, OpeningWorkbook.StockHeaders, stock);
        using var ms = new MemoryStream(); book.SaveAs(ms); return ms.ToArray();
    }

    private static void Put(IXLWorksheet s, int row, params object[] cells)
    { for (var i = 0; i < cells.Length; i++) s.Cell(row, i + 1).Value = XLCellValue.FromObject(cells[i]); }

    private async Task<OpeningReport> Validate(byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(file, "file", "opening.xlsx");
        var response = await _client.PostAsync("/api/opening-import/validate", form);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OpeningReport>())!;
    }

    [Fact]
    public async Task Opening_template_downloads_and_a_good_workbook_passes_the_dry_run_without_writing()
    {
        await CreateTestAdministratorAsync(); await LoginAsTestAdministratorAsync();
        var template = await _client.GetAsync("/api/opening-import/template");
        Assert.Equal(HttpStatusCode.OK, template.StatusCode);
        Assert.Equal(5, new XLWorkbook(await template.Content.ReadAsStreamAsync()).Worksheets.Count);

        await using var before = NewDb();
        var products = before.Products.Count(); var stock = before.StockBalances.Count();
        var report = await Validate(Workbook(
            s => Put(s, 2, "Lights"),
            s => { Put(s, 2, "led-9", "LED bulb", "Lights"); Put(s, 3, "led-8", "LED strip", "Lights"); },
            s => Put(s, 2, "led-9", "ALL", 5, 8),
            s => { Put(s, 2, "led-9", "L1", 10, 3.5); Put(s, 3, "led-8", "L1", 4, 3.5); }));
        Assert.True(report.CanApply, string.Join(" | ", report.Issues.Select(i => i.Message)));
        Assert.Equal(0, report.Errors);
        Assert.Equal(2, report.Summary.NewProducts); Assert.Equal(1, report.Summary.NewCategories);
        Assert.Equal(2, report.Summary.PriceRows); // ALL = the two active branches.
        Assert.Equal(2, report.Summary.StockRows);
        Assert.Equal(35m + 14m, report.Summary.StockByLocation.Sum(l => l.ValueUsd));
        // Dry run wrote nothing.
        Assert.Equal(products, before.Products.Count()); Assert.Equal(stock, before.StockBalances.Count());
    }

    [Fact]
    public async Task Opening_dry_run_reports_each_bad_row_and_refuses_to_apply()
    {
        await CreateTestAdministratorAsync(); await LoginAsTestAdministratorAsync();
        var report = await Validate(Workbook(
            s => { Put(s, 2, "Lights"); Put(s, 3, "lights"); },                           // duplicate category
            s => { Put(s, 2, "A-1", "Bulb", "Missing"); Put(s, 3, "A-2", "Lamp", "Lights"); Put(s, 4, "SKU-1", "Old", "Lights"); },
            s => { Put(s, 2, "A-2", "B1", 10, 5); Put(s, 3, "A-2", "NOPE", 1, 2); Put(s, 4, "A-2", "B1", 10, 12); },
            s => { Put(s, 2, "A-2", "L1", 0, 1); Put(s, 3, "A-2", "L1", 2, 0); Put(s, 4, "ZZZ", "L1", 1, 1); Put(s, 5, "A-2", "L1", 2, 3); }));
        Assert.False(report.CanApply);
        Assert.Contains(report.Issues, i => i.IsError && i.Sheet == OpeningWorkbook.Categories && i.Row == 3);
        Assert.Contains(report.Issues, i => i.IsError && i.Sheet == OpeningWorkbook.Products && i.Row == 2);
        Assert.Contains(report.Issues, i => !i.IsError && i.Sheet == OpeningWorkbook.Products && i.Row == 4); // existing SKU
        Assert.Contains(report.Issues, i => i.IsError && i.Sheet == OpeningWorkbook.Prices && i.Row == 3);    // unknown branch
        Assert.Contains(report.Issues, i => i.IsError && i.Sheet == OpeningWorkbook.Prices && i.Row == 2);    // minimum below baseline
        Assert.Contains(report.Issues, i => i.IsError && i.Sheet == OpeningWorkbook.Stock && i.Row == 2);     // quantity 0
        Assert.Contains(report.Issues, i => i.IsError && i.Sheet == OpeningWorkbook.Stock && i.Row == 3);     // cost 0
        Assert.Contains(report.Issues, i => i.IsError && i.Sheet == OpeningWorkbook.Stock && i.Row == 4);     // unknown SKU
    }

    [Fact]
    public async Task Opening_dry_run_rejects_a_foreign_file_and_a_seller()
    {
        await CreateTestAdministratorAsync(); await LoginAsTestAdministratorAsync();
        var report = await Validate(new byte[] { 1, 2, 3 });
        Assert.False(report.CanApply);
        _client.DefaultRequestHeaders.Authorization = null; Role(MarketApp.Application.Common.Security.AppRoles.Seller, _seller);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/opening-import/template")).StatusCode);
    }
}
