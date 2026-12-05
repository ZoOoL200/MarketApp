using MarketApp.Web.Components.Shared;

namespace MarketApp.Web.Tests;

public sealed class LiveSearchTests
{
    private sealed class SearchPage : PortalPageBase
    {
        public List<string> Queries { get; } = [];

        public Task TypeAsync(string query) => ScheduleSearch(() =>
        {
            Queries.Add(query);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Rapid_edits_use_the_latest_text_and_clearing_reloads_the_list()
    {
        using var page = new SearchPage();
        await Task.WhenAll(page.TypeAsync("م"), page.TypeAsync("منتج"), page.TypeAsync("منت"));
        Assert.Equal("منت", Assert.Single(page.Queries));
        await page.TypeAsync("");
        Assert.Equal(new[] { "منت", "" }, page.Queries);
    }

    [Fact]
    public async Task Leaving_the_page_cancels_pending_search()
    {
        var page = new SearchPage();
        var pending = page.TypeAsync("صنف");
        page.Dispose();
        await pending;
        Assert.Empty(page.Queries);
    }
}
