using MarketApp.Application.Common.Security;
using MarketApp.Infrastructure.Monitoring;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;

// BRD section 7: the owner hears about a branch that did not close its day or a cashier silent for over a day.
public sealed partial class SalesApiTests
{
    [Fact]
    public async Task Owner_is_told_once_a_day_about_an_unclosed_day_and_a_silent_cashier()
    {
        var sale = await Post();
        // Midday UTC (14:00 Sudan): the +30 minute re-run must stay on the same Sudan day, whatever the clock says.
        var now = DateTime.UtcNow.Date.AddHours(12);
        await using (var db = NewDb())
        {
            (await db.SalesInvoices.SingleAsync(s => s.Id == sale.Id)).SoldAtUtc = now.AddDays(-1).AddHours(-1);
            db.CashierRegisters.Add(new() { Id = Guid.NewGuid(), BranchId = _branch, Name = "PC-1", LastUserId = _seller, LastSeenAtUtc = now.AddDays(-2) });
            db.CashierRegisters.Add(new() { Id = Guid.NewGuid(), BranchId = _otherBranch, Name = "PC-2", LastUserId = _seller, LastSeenAtUtc = now.AddMinutes(-3) });
            var finance = new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = AppRoles.FinanceManager, NormalizedName = "FINANCEMANAGER" };
            db.Roles.Add(finance); db.UserRoles.Add(new() { RoleId = finance.Id, UserId = _owner });
            await db.SaveChangesAsync();
        }
        await using (var db = NewDb())
        {
            Assert.Equal(2, await new BranchWatchService(db).RunAsync(now, default));
            Assert.Equal(0, await new BranchWatchService(db).RunAsync(now.AddMinutes(30), default)); // once per day
        }
        await using (var db = NewDb())
        {
            var watch = await db.AuditEvents.Where(a => a.EntityType == BranchWatchService.EntityType).Select(a => a.Id).ToListAsync();
            foreach (var item in await db.NotificationOutbox.Where(o => watch.Contains(o.AuditEventId)).ToListAsync()) await NotificationDispatcher.DispatchAsync(db, item.Id);
            var notes = await db.UserNotifications.Where(n => n.UserId == _owner && watch.Contains(n.AuditEventId)).Select(n => n.Title).ToListAsync();
            Assert.Contains("لم يقفل الفرع يومه · Main", notes);
            Assert.Contains("كاشير الفرع غير متصل منذ أكثر من يوم · Main", notes);
            Assert.DoesNotContain(notes, n => n.Contains("Other"));
            Assert.False(await db.UserNotifications.AnyAsync(n => watch.Contains(n.AuditEventId) && (n.UserId == _manager || n.UserId == _seller)));
        }
    }

    [Fact]
    public async Task Todays_open_sales_and_a_closed_day_raise_nothing()
    {
        await Post(); // today, not closed yet: still normal
        await using var db = NewDb();
        Assert.Equal(0, await new BranchWatchService(db).RunAsync(DateTime.UtcNow, default));
    }
}
