using MarketApp.Application.DTOs.Monitoring;
using MarketApp.Web.Components.Pages;

namespace MarketApp.Web.Tests;

public sealed partial class PortalWebTests
{
    [Theory]
    [InlineData(false, false, "unread", "غير مقروء", true, true)]
    [InlineData(true, false, "read", "مقروء", false, true)]
    [InlineData(true, true, "acknowledged", "تم تأكيد الاطلاع", false, false)]
    public async Task Notice_visibly_distinguishes_read_from_acknowledged(
        bool read, bool acknowledged, string css, string label, bool markRead, bool confirm)
    {
        var now = DateTime.UtcNow;
        var notice = new NotificationDto(Guid.NewGuid(), Guid.NewGuid(), "تنبيه المخزون",
            "Warning", "/notifications", now, read ? now : null, acknowledged ? now : null, null);
        using var stub = new ApiStub { Respond = _ => new { items = new[] { notice }, totalCount = 1, pageNumber = 1, pageSize = 25 } };
        var html = await RenderScope<Notifications>(stub, ["BranchManager"]);
        Assert.Contains($"class=\"notification-card {css}\"", html);
        Assert.Contains(label, html);
        // Compare visible button labels even when an icon precedes the text.
        var labels = System.Text.RegularExpressions.Regex.Matches(
                html, @"<button\b[^>]*>(.*?)</button>", System.Text.RegularExpressions.RegexOptions.Singleline)
            .Select(button => System.Text.RegularExpressions.Regex.Replace(button.Groups[1].Value, "<[^>]+>", "").Trim())
            .ToArray();
        Assert.Equal(markRead, labels.Contains("تمييز كمقروء"));
        Assert.Equal(confirm, labels.Contains("تأكيد الاطلاع"));
    }
}
