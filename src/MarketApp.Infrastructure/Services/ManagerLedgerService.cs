using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Domain.Entity.Finance;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Services;

public sealed class ManagerLedgerService(AppDbContext db) : MarketApp.Application.Interfaces.Services.IManagerLedgerPosting
{
    public const string WithdrawalKind = "Withdrawal", CashShortageKind = "CashShortage", DefectiveReturnKind = "DefectiveReturn";
    // BR-PRF-04: withdrawals and cash shortages lower the manager's balance; they never change profit.
    // A deduction may come before the first settlement, so it opens the account without fixing StartUtc.
    public async Task<Guid> DeductAsync(Guid branchId,Guid managerUserId,string kind,decimal amountSdg,Guid operationId,Guid actorId,string reason,string? reference,CancellationToken ct)
    {
        Check(kind is WithdrawalKind or CashShortageKind or DefectiveReturnKind,"نوع القيد غير معروف.");
        Check(amountSdg>0,"المبلغ يجب أن يكون موجباً.");
        var a=await db.BranchFinanceAccounts.SingleOrDefaultAsync(x=>x.BranchId==branchId,ct);
        if(a is null){var now=DateTime.UtcNow;a=new(){BranchId=branchId,ManagerUserId=managerUserId,StartUtc=now,ThroughUtc=now,HasSettlement=false};db.BranchFinanceAccounts.Add(a);}
        Check(a.ManagerUserId==managerUserId,"حساب هذا الفرع باسم مدير آخر. يلزم تسليم مالي قبل القيد على المدير الجديد.",409);
        a.AvailableSdg-=amountSdg;
        var hash=Hash(new{kind,branchId,managerUserId,amountSdg,operationId});
        return Append(a,operationId,hash,kind,-amountSdg,actorId,reason,reference,null).Id;
    }
    public async Task<decimal> AvailableAsync(Guid branchId,CancellationToken ct)
        =>await db.BranchFinanceAccounts.Where(x=>x.BranchId==branchId).Select(x=>(decimal?)x.AvailableSdg).SingleOrDefaultAsync(ct)??0m;

    private static string Hash(object value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
    private static void Check(bool condition,string message,int status=400){if(!condition)throw new RequestException(status,message);}
    private static void Reason(string? reason)=>Check(!string.IsNullOrWhiteSpace(reason)&&reason.Trim().Length is >=3 and <=1000,"أدخل سبباً واضحاً من 3 إلى 1000 حرف.");
    private static decimal Round(decimal value)=>decimal.Round(value,4,MidpointRounding.AwayFromZero);
    private static decimal Share(decimal net)=>decimal.Floor(decimal.Max(0,net)*10000m/3m)/10000m;
    private static void Version(BranchFinanceAccount? account,int expected)=>Check((account?.Version??0)==expected,"تغيّر الرصيد. حدّث البيانات وأعد المعاينة.",409);
    private async Task<ManagerLedgerEntry?> Replay(Guid operationId,string hash,CancellationToken ct)
    {
        Check(operationId!=Guid.Empty,"معرّف العملية مطلوب.");
        var old=await db.ManagerLedgerEntries.AsNoTracking().SingleOrDefaultAsync(x=>x.ClientOperationId==operationId,ct);
        Check(old is null||old.RequestHash==hash,"استُخدم معرّف العملية لطلب مختلف.",409); return old;
    }
    public async Task<List<FinanceChoice>> ManagersAsync(Guid branchId,CancellationToken ct)=>await
        (from a in db.UserBranchAssignments join u in db.Users on a.UserId equals u.Id
         join ur in db.UserRoles on u.Id equals ur.UserId join role in db.Roles on ur.RoleId equals role.Id
         where a.BranchId==branchId&&u.IsActive&&role.Name==AppRoles.BranchManager
         orderby u.FullName select new FinanceChoice(u.Id,u.FullName)).Distinct().ToListAsync(ct);
    public async Task<ManagerAccountDto> AccountAsync(Guid branchId,CancellationToken ct)
    {
        Check(await db.Branches.AnyAsync(x=>x.Id==branchId,ct),"الفرع غير موجود.",404);
        var a=await db.BranchFinanceAccounts.AsNoTracking().SingleOrDefaultAsync(x=>x.BranchId==branchId,ct);
        return a is null?new(branchId,null,null,null,0,0,0,0,0,0):new(branchId,a.ManagerUserId,a.HasSettlement?a.StartUtc:null,a.HasSettlement?a.ThroughUtc:null,a.Version,
            a.CumulativeNetSdg,a.EntitlementSdg,a.EntitlementSdg-a.AvailableSdg,a.AvailableSdg,decimal.Max(0,-a.CumulativeNetSdg));
    }
    private async Task<SettlementPreviewDto> Calculate(Guid branchId,SettlementRequest r,BranchFinanceAccount? a,CancellationToken ct)
    {
        Reason(r.Reason); Version(a,r.ExpectedVersion);
        Check(r.StartUtc.Kind==DateTimeKind.Utc&&r.ThroughUtc.Kind==DateTimeKind.Utc&&r.StartUtc>=new DateTime(2000,1,1,0,0,0,DateTimeKind.Utc)&&r.StartUtc<r.ThroughUtc&&r.ThroughUtc<=DateTime.UtcNow,
            "استخدم توقيت UTC: البداية من سنة 2000، والنهاية بعد البداية ولا تتجاوز الآن. النهاية غير مشمولة.");
        Check(await db.Branches.AnyAsync(x=>x.Id==branchId&&x.IsActive,ct),"الفرع غير موجود أو غير نشط.",409);
        var settled=a is {HasSettlement:true};
        Check(a is null||(a.ManagerUserId==r.ManagerUserId&&(!settled||a.StartUtc==r.StartUtc)),"لا يمكن تغيير المستفيد أو بداية الحساب بعد اعتماده. تغيير المدير يحتاج تسليماً مالياً مستقلاً.",409);
        Check(!settled||r.ThroughUtc>a!.ThroughUtc,"اختر نهاية بعد آخر اعتماد.",409);
        Check((await ManagersAsync(branchId,ct)).Any(x=>x.Id==r.ManagerUserId),"اختر مديراً نشطاً ومكلفاً بهذا الفرع.");
        decimal sales=0,returns=0,expenses=0;
        await foreach(var l in db.SalesInvoiceLines.AsNoTracking().Where(x=>x.SalesInvoice.BranchId==branchId&&x.SalesInvoice.SoldAtUtc>=r.StartUtc&&x.SalesInvoice.SoldAtUtc<r.ThroughUtc)
            .Select(x=>new{x.Quantity,x.SellingUnitPrice,x.BaselineUnitPriceSnapshot}).AsAsyncEnumerable().WithCancellation(ct))
            sales+=l.Quantity*(l.SellingUnitPrice-l.BaselineUnitPriceSnapshot);
        await foreach(var l in db.SalesReturnLines.AsNoTracking().Where(x=>x.SalesReturn.BranchId==branchId&&x.SalesReturn.CreatedAtUtc>=r.StartUtc&&x.SalesReturn.CreatedAtUtc<r.ThroughUtc)
            .Select(x=>new{x.Quantity,x.Restock,x.SalesInvoiceLine.SellingUnitPrice,x.SalesInvoiceLine.BaselineUnitPriceSnapshot}).AsAsyncEnumerable().WithCancellation(ct))
            // BR-SAL-08/10: a return reverses the branch margin (S − B) whether the piece is sound or defective;
            // the defective piece's B is a DefectiveReturn deduction on the manager (BR-SAL-09/12), not a branch loss.
            returns+=l.Quantity*(l.SellingUnitPrice-l.BaselineUnitPriceSnapshot);
        await foreach(var amount in db.BranchExpenses.AsNoTracking().Where(x=>x.BranchId==branchId&&x.VoidedAtUtc==null&&x.OccurredAtUtc>=r.StartUtc&&x.OccurredAtUtc<r.ThroughUtc)
            .Select(x=>x.Amount).AsAsyncEnumerable().WithCancellation(ct))expenses+=amount;
        var net=Round(sales-returns-expenses);var entitlement=Share(net);var change=entitlement-(a?.EntitlementSdg??0);var available=(a?.AvailableSdg??0)+change;
        var hash=Hash(new{branchId,r.ManagerUserId,r.StartUtc,r.ThroughUtc,r.ExpectedVersion,sales,returns,expenses,net,entitlement,change,available});
        return new(Round(sales),Round(returns),Round(expenses),net,entitlement,decimal.Max(0,net)-entitlement,change,available,decimal.Max(0,-net),hash);
    }
    public async Task<SettlementPreviewDto> PreviewAsync(Guid branchId,SettlementRequest r,CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        return await Calculate(branchId,r,await db.BranchFinanceAccounts.AsNoTracking().SingleOrDefaultAsync(x=>x.BranchId==branchId,ct),ct);
    }
    public async Task<ManagerEntryDto> SettleAsync(Guid branchId,Guid actor,SettlementRequest r,CancellationToken ct)
    {
        Reason(r.Reason);var hash=Hash(new{kind="Settlement",branchId,actor,r});
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var previous=await Replay(r.ClientOperationId,hash,ct);if(previous is not null)return ToDto(previous);
        var a=await db.BranchFinanceAccounts.SingleOrDefaultAsync(x=>x.BranchId==branchId,ct);
        var p=await Calculate(branchId,r,a,ct);Check(r.PreviewHash==p.PreviewHash,"المعاينة مفقودة أو تغيّرت البيانات. أعد المعاينة قبل الاعتماد.",409);
        if(a is null){a=new(){BranchId=branchId,ManagerUserId=r.ManagerUserId,StartUtc=r.StartUtc};db.BranchFinanceAccounts.Add(a);}
        if(!a.HasSettlement){a.StartUtc=r.StartUtc;a.HasSettlement=true;}
        a.ThroughUtc=r.ThroughUtc;a.CumulativeNetSdg=p.CumulativeNetSdg;a.EntitlementSdg=p.ManagerEntitlementSdg;a.AvailableSdg=p.AvailableAfterSdg;
        var entry=Append(a,r.ClientOperationId,hash,"Settlement",p.ChangeSdg,actor,r.Reason,null,null);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return ToDto(entry);
    }
    // Approved 2026-12-11: month close fixes every branch's 1/3 (manager) and 2/3 (owner) for that month, and settles the
    // manager's ledger through the month end. Safe to repeat: a month whose shares exist is returned as it is.
    public async Task<List<MonthShareDto>> CloseMonthSharesAsync(Guid monthCloseId,Guid actor,CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var m=await db.MonthCloses.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==monthCloseId,ct)??throw new RequestException(404,"إقفال الشهر غير موجود.");
        var names=await db.Branches.AsNoTracking().ToDictionaryAsync(b=>b.Id,b=>b.Name,ct);
        var existing=await db.MonthCloseShares.AsNoTracking().Where(x=>x.MonthCloseId==m.Id).ToListAsync(ct);
        if(existing.Count>0)return existing.Select(x=>Share(x,names)).OrderBy(x=>x.BranchName).ToList();
        var start=MarketApp.Application.Services.MonthLock.MonthStartUtc(m.Year,m.Month);var end=DateTime.SpecifyKind(m.PeriodEndUtc,DateTimeKind.Utc);
        var reason=$"إقفال شهر {m.Month:D2}/{m.Year}";var rows=new List<MarketApp.Domain.Entity.Finance.MonthCloseShare>();
        foreach(var branchId in names.Keys)
        {
            var a=await db.BranchFinanceAccounts.SingleOrDefaultAsync(x=>x.BranchId==branchId,ct);
            var accountStart=a is null?(DateTime?)null:DateTime.SpecifyKind(a.StartUtc,DateTimeKind.Utc);
            var origin=a is {HasSettlement:true}&&accountStart<start?accountStart.Value:BusinessReportService.LedgerOrigin;
            var before=origin<start?await NetAsync(branchId,origin,start,ct):0m;var month=await NetAsync(branchId,start,end,ct);
            var managerShare=BusinessReportService.Share(Round(before+month))-BusinessReportService.Share(Round(before));
            var row=new MarketApp.Domain.Entity.Finance.MonthCloseShare{MonthCloseId=m.Id,BranchId=branchId,BranchNetSdg=Round(month),ManagerShareSdg=managerShare,OwnerShareSdg=Round(month)-managerShare};
            var managers=await ManagersAsync(branchId,ct);
            Guid? manager=a is not null?a.ManagerUserId:managers.Count==1?managers[0].Id:null;
            row.ManagerUserId=manager;
            if(manager is null)row.Note=managers.Count==0?"لا يوجد مدير نشط للفرع؛ لم يُرحَّل الثلث.":"أكثر من مدير للفرع؛ اعتمد الثلث يدوياً.";
            else if(!managers.Any(x=>x.Id==manager))row.Note="صاحب الحساب لم يعد مديراً نشطاً؛ يلزم تسليم مالي.";
            else if(a is {HasSettlement:true}&&a.ThroughUtc>=end)row.Note="سبق اعتماد الثلث يدوياً حتى ما بعد نهاية الشهر.";
            else if(month!=0||a is null||!a.HasSettlement||a.ThroughUtc<end)
            {
                var request=new SettlementRequest{ManagerUserId=manager.Value,StartUtc=a is {HasSettlement:true}?accountStart!.Value:origin,ThroughUtc=end,
                    ExpectedVersion=a?.Version??0,Reason=reason,ClientOperationId=MonthOperation(m.Id,branchId)};
                var p=await Calculate(branchId,request,a,ct);
                if(a is null){a=new(){BranchId=branchId,ManagerUserId=manager.Value,StartUtc=request.StartUtc};db.BranchFinanceAccounts.Add(a);}
                if(!a.HasSettlement){a.StartUtc=request.StartUtc;a.HasSettlement=true;}
                a.ThroughUtc=end;a.CumulativeNetSdg=p.CumulativeNetSdg;a.EntitlementSdg=p.ManagerEntitlementSdg;a.AvailableSdg=p.AvailableAfterSdg;
                row.LedgerEntryId=Append(a,request.ClientOperationId,Hash(new{kind="MonthClose",branchId,m.Id}),"Settlement",p.ChangeSdg,actor,reason,null,null).Id;
            }
            rows.Add(row);
        }
        db.MonthCloseShares.AddRange(rows);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        return rows.Select(x=>Share(x,names)).OrderBy(x=>x.BranchName).ToList();
    }
    private static MonthShareDto Share(MarketApp.Domain.Entity.Finance.MonthCloseShare x,IReadOnlyDictionary<Guid,string> names)=>
        new(x.BranchId,names.GetValueOrDefault(x.BranchId,""),x.ManagerUserId,x.BranchNetSdg,x.ManagerShareSdg,x.OwnerShareSdg,x.Note);
    public async Task<List<MonthShareDto>> MonthSharesAsync(Guid monthCloseId,CancellationToken ct)
    {
        var names=await db.Branches.AsNoTracking().ToDictionaryAsync(b=>b.Id,b=>b.Name,ct);
        return (await db.MonthCloseShares.AsNoTracking().Where(x=>x.MonthCloseId==monthCloseId).ToListAsync(ct)).Select(x=>Share(x,names)).OrderBy(x=>x.BranchName).ToList();
    }
    private static Guid MonthOperation(Guid monthCloseId,Guid branchId)
    {
        var bytes=SHA256.HashData(Encoding.UTF8.GetBytes($"month-close:{monthCloseId:N}:{branchId:N}"));return new Guid(bytes.AsSpan(0,16));
    }
    private async Task<decimal> NetAsync(Guid branchId,DateTime from,DateTime to,CancellationToken ct)
    {
        decimal sales=0,returns=0,expenses=0;
        await foreach(var l in db.SalesInvoiceLines.AsNoTracking().Where(x=>x.SalesInvoice.BranchId==branchId&&x.SalesInvoice.SoldAtUtc>=from&&x.SalesInvoice.SoldAtUtc<to)
            .Select(x=>new{x.Quantity,x.SellingUnitPrice,x.BaselineUnitPriceSnapshot}).AsAsyncEnumerable().WithCancellation(ct))sales+=l.Quantity*(l.SellingUnitPrice-l.BaselineUnitPriceSnapshot);
        await foreach(var l in db.SalesReturnLines.AsNoTracking().Where(x=>x.SalesReturn.BranchId==branchId&&x.SalesReturn.CreatedAtUtc>=from&&x.SalesReturn.CreatedAtUtc<to)
            .Select(x=>new{x.Quantity,x.SalesInvoiceLine.SellingUnitPrice,x.SalesInvoiceLine.BaselineUnitPriceSnapshot}).AsAsyncEnumerable().WithCancellation(ct))returns+=l.Quantity*(l.SellingUnitPrice-l.BaselineUnitPriceSnapshot);
        await foreach(var amount in db.BranchExpenses.AsNoTracking().Where(x=>x.BranchId==branchId&&x.VoidedAtUtc==null&&x.OccurredAtUtc>=from&&x.OccurredAtUtc<to)
            .Select(x=>x.Amount).AsAsyncEnumerable().WithCancellation(ct))expenses+=amount;
        return sales-returns-expenses;
    }
    public async Task<ManagerEntryDto> PayAsync(Guid branchId,Guid actor,ManagerPaymentRequest r,CancellationToken ct)
    {
        Reason(r.Reason);Check(!string.IsNullOrWhiteSpace(r.Reference)&&r.Reference.Trim().Length is >=3 and <=150,"مرجع الاستلام مطلوب (3–150 حرفاً).");
        Check(r.AmountSdg>0&&r.AmountSdg<=1000000000000m&&Round(r.AmountSdg)==r.AmountSdg,"أدخل مبلغاً موجباً حتى أربع منازل عشرية.");
        var hash=Hash(new{kind="Payment",branchId,actor,r});
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var previous=await Replay(r.ClientOperationId,hash,ct);if(previous is not null)return ToDto(previous);
        var a=await db.BranchFinanceAccounts.SingleOrDefaultAsync(x=>x.BranchId==branchId,ct)??throw new RequestException(409,"اعتمد استحقاق المدير أولاً.");
        Version(a,r.ExpectedVersion);Check(r.AmountSdg<=a.AvailableSdg||r.AllowAdvance,"المبلغ يتجاوز المستحق المتاح. السحب فوق الرصيد يحتاج موافقتك الصريحة (AllowAdvance).",409);
        Check((await ManagersAsync(branchId,ct)).Any(x=>x.Id==a.ManagerUserId),"المستفيد لم يعد مديراً نشطاً لهذا الفرع. يلزم تسليم مالي قبل الصرف.",409);
        a.AvailableSdg-=r.AmountSdg;var entry=Append(a,r.ClientOperationId,hash,"Payment",-r.AmountSdg,actor,r.Reason,r.Reference,null);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return ToDto(entry);
    }
    public async Task<ManagerEntryDto> ReverseAsync(Guid branchId,Guid entryId,Guid actor,ReversePaymentRequest r,CancellationToken ct)
    {
        Reason(r.Reason);var hash=Hash(new{kind="Reversal",branchId,entryId,actor,r});
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var previous=await Replay(r.ClientOperationId,hash,ct);if(previous is not null)return ToDto(previous);
        var original=await db.ManagerLedgerEntries.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==entryId&&x.BranchId==branchId&&x.Kind=="Payment",ct)??throw new RequestException(404,"سجل الصرف غير موجود.");
        Check(!await db.ManagerLedgerEntries.AnyAsync(x=>x.ReversesEntryId==entryId,ct),"تم عكس هذا الصرف سابقاً.",409);
        var a=await db.BranchFinanceAccounts.SingleAsync(x=>x.BranchId==branchId,ct);Version(a,r.ExpectedVersion);
        a.AvailableSdg-=original.ChangeSdg;var entry=Append(a,r.ClientOperationId,hash,"Reversal",-original.ChangeSdg,actor,r.Reason,original.Reference,entryId);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return ToDto(entry);
    }
    private ManagerLedgerEntry Append(BranchFinanceAccount a,Guid id,string hash,string kind,decimal change,Guid actor,string reason,string? reference,Guid? reversed)
    {
        a.Version++;a.Sequence++;
        var e=new ManagerLedgerEntry{ClientOperationId=id,RequestHash=hash,BranchId=a.BranchId,ManagerUserId=a.ManagerUserId,Sequence=a.Sequence,
            Kind=kind,ChangeSdg=change,AvailableAfterSdg=a.AvailableSdg,EntitlementSdg=a.EntitlementSdg,CumulativeNetSdg=a.CumulativeNetSdg,
            ThroughUtc=a.ThroughUtc,CreatedByUserId=actor,Reason=reason.Trim(),Reference=reference?.Trim(),ReversesEntryId=reversed};
        db.ManagerLedgerEntries.Add(e);return e;
    }
    public async Task<PagedResult<ManagerEntryDto>> EntriesAsync(Guid branchId,PageQuery page,CancellationToken ct)
    {
        Check(page.PageNumber is >=1 and <=1000000&&page.PageSize is >=1 and <=100,"ترقيم الصفحة غير صحيح.");
        var q=db.ManagerLedgerEntries.AsNoTracking().Where(x=>x.BranchId==branchId);var count=await q.CountAsync(ct);
        var rows=await q.OrderByDescending(x=>x.Sequence).Skip((page.PageNumber-1)*page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(rows.Select(ToDto).ToList(),count,page.PageNumber,page.PageSize);
    }
    public static ManagerEntryDto ToDto(ManagerLedgerEntry e)=>new(e.Id,e.ClientOperationId,e.BranchId,e.ManagerUserId,e.Sequence,e.Kind,e.ChangeSdg,e.AvailableAfterSdg,
        e.EntitlementSdg,e.CumulativeNetSdg,e.ThroughUtc,e.ReversesEntryId,e.CreatedByUserId,e.CreatedAtUtc,e.Reason,e.Reference);
}
