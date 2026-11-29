using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Domain.Entity.Finance;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;
public sealed partial class SalesApiTests
{
    private string Ledger=>$"/api/manager-ledger/{_branch}";
    private SettlementRequest CloseRequest(int version=0)=>new(){ClientOperationId=Guid.NewGuid(),ManagerUserId=_manager,
        StartUtc=DateTime.UtcNow.Date.AddDays(-2),ThroughUtc=DateTime.UtcNow,ExpectedVersion=version,Reason="Period approval"};
    private async Task<SettlementPreviewDto> PreviewLedger(SettlementRequest r)
    {
        var response=await _client.PostAsJsonAsync(Ledger+"/preview",r);
        Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());
        var preview=(await response.Content.ReadFromJsonAsync<SettlementPreviewDto>())!;r.PreviewHash=preview.PreviewHash;return preview;
    }
    private async Task<ManagerEntryDto> CloseLedger(SettlementRequest r)
    {
        await PreviewLedger(r);var response=await _client.PostAsJsonAsync(Ledger+"/settlements",r);
        Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());return (await response.Content.ReadFromJsonAsync<ManagerEntryDto>())!;
    }
    private ManagerPaymentRequest Payment(decimal amount,int version=1)=>new(){ClientOperationId=Guid.NewGuid(),AmountSdg=amount,ExpectedVersion=version,Reason="Cash received",Reference="Receipt 001"};
    [Fact]public async Task Ledger_third_after_expenses_and_payment_do_not_double_deduct()
    {
        await Post(Request(2,100100)); // Branch margin 200000.
        Role(AppRoles.FinanceManager,_owner);await PostExpense(Expense(20000));
        var r=CloseRequest();var p=await PreviewLedger(r);Assert.Equal(180000,p.CumulativeNetSdg);Assert.Equal(60000,p.ManagerEntitlementSdg);Assert.Equal(120000,p.OwnerBranchEntitlementSdg);
        var credit=await CloseLedger(r);Assert.Equal(60000,credit.ChangeSdg);
        var response=await _client.PostAsJsonAsync(Ledger+"/payments",Payment(20000));Assert.Equal(HttpStatusCode.OK,response.StatusCode);
        var a=(await _client.GetFromJsonAsync<ManagerAccountDto>(Ledger))!;Assert.Equal(40000,a.AvailableSdg);Assert.Equal(60000,a.EntitlementSdg);Assert.Equal(20000,a.PaidSdg);
        await using var db=NewDb();Assert.Single(await db.BranchExpenses.ToListAsync());Assert.Equal(2,await db.ManagerLedgerEntries.CountAsync());
    }
    [Fact]public async Task Ledger_requests_are_idempotent_and_reusing_identifier_with_different_body_fails()
    {
        await Post();Role(AppRoles.FinanceManager,_owner);var r=CloseRequest();var entry=await CloseLedger(r);
        var retry=await _client.PostAsJsonAsync(Ledger+"/settlements",r);Assert.Equal(entry.Id,(await retry.Content.ReadFromJsonAsync<ManagerEntryDto>())!.Id);
        var payment=Payment(10);var paid=await _client.PostAsJsonAsync(Ledger+"/payments",payment);Assert.Equal(HttpStatusCode.OK,paid.StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync(Ledger+"/payments",payment)).StatusCode);
        payment.AmountSdg=11;Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(Ledger+"/payments",payment)).StatusCode);
        await using var db=NewDb();Assert.Equal(2,await db.ManagerLedgerEntries.CountAsync());
    }
    [Fact]public async Task Ledger_rejects_excess_payment_and_stale_balance()
    {
        await Post();Role(AppRoles.FinanceManager,_owner);await CloseLedger(CloseRequest());
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(Ledger+"/payments",Payment(1000))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync(Ledger+"/payments",Payment(10))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(Ledger+"/payments",Payment(10))).StatusCode);
        await using var db=NewDb();Assert.Equal(2,await db.ManagerLedgerEntries.CountAsync());
    }
    [Fact]public async Task Ledger_reverses_payment_once_and_keeps_original_evidence()
    {
        await Post();Role(AppRoles.FinanceManager,_owner);var close=await CloseLedger(CloseRequest());
        var response=await _client.PostAsJsonAsync(Ledger+"/payments",Payment(10));var paid=(await response.Content.ReadFromJsonAsync<ManagerEntryDto>())!;
        var reverse=new ReversePaymentRequest{ClientOperationId=Guid.NewGuid(),ExpectedVersion=2,Reason="Cash returned to branch"};var url=Ledger+$"/payments/{paid.Id}/reverse";
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync(url,reverse)).StatusCode);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync(url,reverse)).StatusCode);
        reverse.ClientOperationId=Guid.NewGuid();reverse.ExpectedVersion=3;Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(url,reverse)).StatusCode);
        var a=(await _client.GetFromJsonAsync<ManagerAccountDto>(Ledger))!;Assert.Equal(close.ChangeSdg,a.AvailableSdg);Assert.Equal(0,a.PaidSdg);
        await using var db=NewDb();Assert.Equal(3,await db.ManagerLedgerEntries.CountAsync());Assert.Equal(-10,(await db.ManagerLedgerEntries.FindAsync(paid.Id))!.ChangeSdg);
    }
    [Fact]public async Task Ledger_late_return_creates_negative_adjustment_and_blocks_payout()
    {
        var sale=await Post();Role(AppRoles.FinanceManager,_owner);var credit=await CloseLedger(CloseRequest());
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync(Ledger+"/payments",Payment(credit.ChangeSdg))).StatusCode);
        Role(AppRoles.BranchManager,_manager);var response=await ReturnSale(sale,ReturnRequest(sale,2));Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());
        Role(AppRoles.FinanceManager,_owner);var correction=await CloseLedger(CloseRequest(2));Assert.Equal(-credit.ChangeSdg,correction.ChangeSdg);
        var a=(await _client.GetFromJsonAsync<ManagerAccountDto>(Ledger))!;Assert.Equal(0,a.EntitlementSdg);Assert.Equal(-credit.ChangeSdg,a.AvailableSdg);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(Ledger+"/payments",Payment(1,3))).StatusCode);
        await using var db=NewDb();Assert.Equal(credit.ChangeSdg,(await db.ManagerLedgerEntries.FindAsync(credit.Id))!.ChangeSdg);
    }
    [Fact]public async Task Ledger_carries_loss_and_late_expenses_before_releasing_third()
    {
        Role(AppRoles.FinanceManager,_owner);await PostExpense(Expense(100));var loss=await CloseLedger(CloseRequest());Assert.Equal(0,loss.ChangeSdg);Assert.Equal(-100,loss.CumulativeNetSdg);
        Role(AppRoles.Seller,_seller);await Post();Role(AppRoles.FinanceManager,_owner);
        var r=CloseRequest(1);var preview=await PreviewLedger(r);Assert.Equal(40,preview.CumulativeNetSdg);Assert.Equal(13.3333m,preview.ManagerEntitlementSdg);
        var old=Expense(10);old.OccurredAtUtc=DateTime.UtcNow.Date.AddDays(-1);await PostExpense(old);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(Ledger+"/settlements",r)).StatusCode);
        var adjustment=await CloseLedger(r);Assert.Equal(10,adjustment.ChangeSdg);
    }
    [Fact]public async Task Ledger_manager_can_only_read_own_assigned_account()
    {
        await Post();Role(AppRoles.FinanceManager,_owner);await CloseLedger(CloseRequest());Role(AppRoles.BranchManager,_manager);
        Assert.Equal(HttpStatusCode.OK,(await _client.GetAsync(Ledger)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync($"/api/manager-ledger/{_otherBranch}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync(Ledger+"/payments",Payment(1))).StatusCode);
        Role(AppRoles.BranchManager,_otherSeller);Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(Ledger)).StatusCode);
        Role(AppRoles.Seller,_seller);Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(Ledger)).StatusCode);
        Role(AppRoles.SystemAuditor,_owner);Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync(Ledger+"/settlements",CloseRequest())).StatusCode);
    }
    [Fact]public async Task Ledger_is_append_only_and_generates_audit_and_notifications()
    {
        await Post();Role(AppRoles.FinanceManager,_owner);var e=await CloseLedger(CloseRequest());
        await using var db=NewDb();var audit=await db.AuditEvents.SingleAsync(x=>x.EntityType==nameof(ManagerLedgerEntry)&&x.EntityId==e.Id.ToString());
        Assert.Contains("ChangeSdg",audit.ChangesJson);Assert.True(await db.NotificationOutbox.AnyAsync(x=>x.AuditEventId==audit.Id));
        var entity=await db.ManagerLedgerEntries.SingleAsync();entity.ChangeSdg=0;await Assert.ThrowsAsync<InvalidOperationException>(()=>db.SaveChangesAsync());
    }
    [Fact]public async Task Ledger_cannot_change_beneficiary_start_or_approve_future()
    {
        Role(AppRoles.FinanceManager,_owner);var first=CloseRequest();await CloseLedger(first);
        var next=CloseRequest(1);next.StartUtc=next.StartUtc.AddDays(1);Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(Ledger+"/preview",next)).StatusCode);
        next=CloseRequest(1);next.ManagerUserId=_seller;Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(Ledger+"/preview",next)).StatusCode);
        next=CloseRequest(1);next.ThroughUtc=DateTime.UtcNow.AddDays(1);Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync(Ledger+"/preview",next)).StatusCode);
    }
    [Fact]public async Task Manager_with_seller_role_still_cannot_receive_salary()
    {
        await using(var db=NewDb()){var role=await db.Roles.SingleAsync(x=>x.Name==AppRoles.Seller);db.UserRoles.Add(new(){UserId=_manager,RoleId=role.Id});await db.SaveChangesAsync();}
        Role(AppRoles.FinanceManager,_owner);var r=Expense(500);r.EmployeeUserId=_manager;
        Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync(Base+"/expenses",r)).StatusCode);
        var body=await _client.GetStringAsync(Base+"/staff");Assert.DoesNotContain(_manager.ToString(),body);
    }
    [PostgresFact]public async Task Concurrent_manager_payments_cannot_overspend()
    {
        await Post(Request(1,400));Role(AppRoles.FinanceManager,_owner);await CloseLedger(CloseRequest());
        var responses=await Task.WhenAll(_client.PostAsJsonAsync(Ledger+"/payments",Payment(80)),_client.PostAsJsonAsync(Ledger+"/payments",Payment(80)));
        Assert.Single(responses,x=>x.StatusCode==HttpStatusCode.OK);Assert.Single(responses,x=>x.StatusCode==HttpStatusCode.Conflict);
        var account=(await _client.GetFromJsonAsync<ManagerAccountDto>(Ledger))!;Assert.Equal(20,account.AvailableSdg);
    }
}
