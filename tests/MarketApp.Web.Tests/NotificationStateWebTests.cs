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
        Assert.Equal(markRead, html.Contains(">تمييز كمقروء</button>"));
        Assert.Equal(confirm, html.Contains(">تأكيد الاطلاع</button>"));
    }
}
