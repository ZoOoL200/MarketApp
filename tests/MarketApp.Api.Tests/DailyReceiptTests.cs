using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Services;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Api.Tests;

public sealed partial class SalesApiTests
{
    [Fact]
    public async Task Daily_receipt_rejection_and_replay_do_not_consume_numbers()
    {
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(Base + "/sales", Request(20))).StatusCode);
        var request = Request(1);
        var first = await Post(request);
        var day = SaleReceiptNumber.BusinessDay(first.SoldAtUtc);
        Assert.Equal(SaleReceiptNumber.Format("B1", day, 1), first.Number);
        var replay = await _client.PostAsJsonAsync(Base + "/sales", request);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(first.Number, (await replay.Content.ReadFromJsonAsync<SaleDto>())!.Number);
        var second = await Post(Request(1));
        var nextDay = SaleReceiptNumber.BusinessDay(second.SoldAtUtc);
        Assert.Equal(SaleReceiptNumber.Format("B1", nextDay, nextDay == day ? 2 : 1), second.Number);
        Assert.Equal(8, await Stock());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Daily_receipt_offline_lookup_respects_original_day_and_seller(bool oldTill)
    {
        var draft = Offline(1);
        var day = SaleReceiptNumber.BusinessDay(DateTime.UtcNow).AddDays(-1);
        draft.SoldAtUtc = TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(23,59)), SaleReceiptNumber.BranchZone);
        await using (var db = NewDb())
        {
            var old = draft.SoldAtUtc.AddHours(-2);
            await db.BranchProductPriceHistories.ExecuteUpdateAsync(s => s.SetProperty(h => h.ChangedAtUtc, old));
            await db.StockCostHistories.ExecuteUpdateAsync(s => s.SetProperty(h => h.EffectiveAtUtc, old));
        }
        var reference = oldTill ? FormattableString.Invariant($"L-{day:yyMMdd}-{draft.Sale.ClientSaleId.ToString("N")[..12].ToUpperInvariant()}")
                                : SaleReceiptNumber.OfflineReference(draft.Sale.ClientSaleId, day);
        draft.Sale.Notes = SaleReceiptNumber.OfflineNotePrefix + reference;
        var response = await _client.PostAsJsonAsync(Base + "/sales/sync", draft);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sale = (await response.Content.ReadFromJsonAsync<SaleDto>())!;
        Assert.Equal(SaleReceiptNumber.Format("B1", day, 1), sale.Number);
        var path = Base + "/sales/register-receipt?number=" + reference;
        Assert.Equal(sale.Id, (await _client.GetFromJsonAsync<SaleDto>(path))!.Id);
        var page = await _client.GetFromJsonAsync<PagedResult<SaleDto>>(Base + "/sales?Search=" + reference);
        Assert.Equal(sale.Id, Assert.Single(page!.Items).Id);
        var today = await Post(Request(1));
        Assert.Equal(SaleReceiptNumber.Format("B1", SaleReceiptNumber.BusinessDay(today.SoldAtUtc), 1), today.Number);
        Role(AppRoles.Seller, _otherSeller);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData(999, "0999")]
    [InlineData(1000, "1000")]
    [InlineData(1001, "1001")]
    [InlineData(10000, "10000")]
    public void Daily_receipt_uses_sudan_midnight_and_at_least_four_digits(int sequence, string suffix)
    {
        var midnight = new DateTime(2026, 11, 29, 22, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(2026, 11, 29), SaleReceiptNumber.BusinessDay(midnight.AddTicks(-1)));
        Assert.Equal("B01-20261130-" + suffix, SaleReceiptNumber.Format("B01", SaleReceiptNumber.BusinessDay(midnight), sequence));
    }

    [Fact]
    public async Task Daily_receipt_legacy_invoice_stays_searchable()
    {
        var old = await Post(Request(1));
        var legacy = "SI-" + old.Id.ToString("N");
        await using (var db = NewDb())
        {
            var invoice = await db.SalesInvoices.SingleAsync();
            invoice.Number = legacy;
            invoice.ReceiptDay = null;
            invoice.ReceiptBranchCode = null;
            invoice.ReceiptSequence = null;
            await db.SaveChangesAsync();
        }
        var receipt = await _client.GetFromJsonAsync<SaleDto>(Base + "/sales/register-receipt?number=" + legacy);
        Assert.Equal(old.Id, receipt!.Id);
        Assert.EndsWith("-0001", (await Post(Request(1))).Number);
    }

    [PostgresFact]
    public async Task Daily_receipt_two_parallel_checkouts_get_distinct_numbers()
    {
        var sales = await Task.WhenAll(Post(Request(1)), Post(Request(1)));
        Assert.NotEqual(sales[0].Number, sales[1].Number);
        Assert.Equal(8, await Stock());
    }
}
