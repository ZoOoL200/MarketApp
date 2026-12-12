using MarketApp.Application.Common.Security;
using MarketApp.Domain.Enums;
using System.Text.Json;
using MarketApp.Domain.Entity.Monitoring;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Monitoring;
public static class NotificationRouting
{
 public static bool NeedsDelivery(AuditEvent a) => a.EntityType is not
     ("PurchaseCurrencySnapshot" or "PurchaseInvoiceLine" or "StockTransferLine" or
      "SalesInvoiceLine" or "SalesReturnLine" or "StockBalance" or "StockMovement" or "ApplicationUserBranch" or
      "GoodsRequestLine" or "PurchaseCorrectionLine" or "PurchaseReceipt" or "PurchaseReceiptLine");
 public static string Link(AuditEvent a)=>a.EntityType switch{"BulkPriceChange"=>"/bulk-pricing/"+a.EntityId,"PurchaseCurrencySnapshot" when Guid.TryParse(a.EntityId,out _)=>"/purchase-invoices/"+a.EntityId,"PurchaseInvoice" when Guid.TryParse(a.EntityId,out _)=>"/purchase-invoices/"+a.EntityId,"StockTransfer" when Guid.TryParse(a.EntityId,out _)=>"/stock-transfers/"+a.EntityId,"PriceProtection"=>"/pricing","UsdPricingActivation"=>"/usd-pricing","ExchangeRate"=>"/exchange-rates","ManagerLedgerEntry"=>"/manager-ledger","BranchExpense"=>"/branch-expenses","StakeholderExpense"=>"/stakeholder-expenses","BranchProductPrice"=>"/pricing",
  "DailyClosing"=>"/daily-closings","WithdrawalRequest"=>"/withdrawals","GoodsRequest"=>"/goods-requests","PendingOfflineSale"=>"/pending-sales",_=>"/notifications"};
 private static bool Assigned(AuditEvent a,string key)
 {
     using var doc=JsonDocument.Parse(a.ChangesJson);
     return doc.RootElement.ValueKind==JsonValueKind.Object && doc.RootElement.TryGetProperty(key,out var v) &&
         v.ValueKind==JsonValueKind.Object && v.TryGetProperty("after",out var after) && after.ValueKind==JsonValueKind.String;
 }
 // Batch 6: string statuses (GoodsRequest, PendingOfflineSale) read the same way as enum ones.
 internal static string? TextAfter(AuditEvent a,string key)
 {
     using var doc=JsonDocument.Parse(a.ChangesJson);
     return doc.RootElement.ValueKind==JsonValueKind.Object && doc.RootElement.TryGetProperty(key,out var v) &&
         v.ValueKind==JsonValueKind.Object && v.TryGetProperty("after",out var after) && after.ValueKind is JsonValueKind.String or JsonValueKind.Number
         ? after.ToString() : null;
 }
 private static string? Batch6Title(AuditEvent a)=>a.EntityType switch{
  "DailyClosing"=>StatusAfter<DailyClosingStatus>(a) switch{DailyClosingStatus.Submitted=>"إقفال يومي بانتظار تأكيد المالية",
      DailyClosingStatus.Confirmed=>"أكّدت المالية الإقفال اليومي",DailyClosingStatus.Returned=>"أعادت المالية الإقفال لإعادة العد",_=>null},
  "WithdrawalRequest"=>StatusAfter<WithdrawalStatus>(a) switch{WithdrawalStatus.Pending=>"طلب سحب بانتظار موافقة المالية",
      WithdrawalStatus.Approved=>a.Action=="Added"?"حُوِّل مصروف إلى سحب شخصي":"وافقت المالية على طلب السحب",
      WithdrawalStatus.Rejected=>"رفضت المالية طلب السحب",WithdrawalStatus.Cancelled=>"ألغى المدير طلب السحب",_=>null},
  "GoodsRequest"=>TextAfter(a,"Status") switch{"Open"=>"طلب بضاعة جديد من فرع","Fulfilled"=>"جُهِّز طلب البضاعة بتحويل",
      "Rejected"=>"رُفض طلب البضاعة","Cancelled"=>"ألغى الفرع طلب البضاعة",_=>null},
  "PendingOfflineSale"=>TextAfter(a,"Status") switch{"Pending"=>"بيع بدون اتصال معلّق بانتظار المراجعة",
      "Posted"=>"رُحِّل بيع معلّق","Voided"=>"أُلغي بيع معلّق · أعد المبلغ للعميل",_=>null},
  "BranchWatch"=>(a.Action=="ClosingOverdue"?"لم يقفل الفرع يومه":"كاشير الفرع غير متصل منذ أكثر من يوم")+(TextOf(a,"Name") is { } name?" · "+name:""),
  _=>null};
 private static string? TextOf(AuditEvent a,string field)
 {
     using var json=JsonDocument.Parse(a.ChangesJson);
     return json.RootElement.ValueKind==JsonValueKind.Object&&json.RootElement.TryGetProperty(field,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
 }
 public static string Title(AuditEvent a)=>Batch6Title(a) ??(
  a.EntityType=="BranchRequest" ? (a.Action=="Added" ? "طلب جديد بانتظار مراجعة المالية" :
    a.ChangesJson.Contains("\"after\":\"Approved\"") ? "اعتمدت المالية الطلب" : "رفضت المالية الطلب") :
   a.EntityType=="StockTransfer" && Assigned(a,"CentralReviewerId") ? "قبل المركزي طلب الشحن" :
  a.EntityType=="StockTransfer" && Assigned(a,"FinanceReviewerId") ? "تحويل معتمد من المالية" : a.EntityType=="StockTransfer" ? StatusAfter<StockTransferStatus>(a) switch{
  StockTransferStatus.InTransit=>"تحويل وارد بانتظار الاستلام",StockTransferStatus.ReturnRequested=>"طلب استرجاع شحنة",
  StockTransferStatus.Received=>a.ChangesJson.Contains("\"ReceiptNote\"")?"استُلمت الشحنة مع ملاحظة نقص أو تلف أو زيادة":"تم استلام الشحنة",StockTransferStatus.Returned=>"عادت الشحنة إلى المصدر",
  StockTransferStatus.Draft=>"طلب تحويل جديد",StockTransferStatus.Cancelled=>"أُلغيت مسودة التحويل",_=>"تحديث تحويل مخزون"} :
  a.EntityType=="PurchaseInvoice" && a.Action=="Added" ? "فاتورة مشتريات جديدة بانتظار موافقة المالية" :
  a.EntityType=="PurchaseInvoice" && ReviewDecision(a) is bool approved ? (approved ? "اعتمدت المالية فاتورة المشتريات · رحّلها إلى المخزن المركزي" : "أعادت المالية فاتورة المشتريات للتصحيح") :
  a.EntityType=="PurchaseInvoice" && StatusAfter<PurchaseInvoiceStatus>(a)==PurchaseInvoiceStatus.Posted?"فاتورة مشتريات مُرحّلة بانتظار الاستلام":
  a.EntityType=="PurchaseInvoice" && StatusAfter<PurchaseInvoiceStatus>(a)==PurchaseInvoiceStatus.PartiallyReceived?"استلام مشتريات ناقص · راجع المورّد":$"{Label(a.EntityType)} — {ActionLabel(a.Action)}");
 private static bool? ReviewDecision(AuditEvent a)
 {
     using var doc=JsonDocument.Parse(a.ChangesJson);
     return doc.RootElement.ValueKind==JsonValueKind.Object && doc.RootElement.TryGetProperty("FinanceApproved",out var change) && change.ValueKind==JsonValueKind.Object && change.TryGetProperty("after",out var after) &&
         after.ValueKind is JsonValueKind.True or JsonValueKind.False ? after.GetBoolean() : null;
 }
 // The card names the document by its readable number (PO-…, TR-KRT-…), never by its internal identifier.
 public static async Task<string> TitleWithNumberAsync(AppDbContext db,AuditEvent a,CancellationToken ct)
 {
     var title=Title(a);
     var number=Guid.TryParse(a.EntityId,out var id)?await DocumentNumberAsync(db,a.EntityType,id,ct):null;
     return string.IsNullOrEmpty(number)||title.Contains(number)?title:(title+" · "+number).Length<=300?title+" · "+number:title;
 }
 public static Task<string?> DocumentNumberAsync(AppDbContext db,string entityType,Guid id,CancellationToken ct)=>entityType switch{
  "PurchaseInvoice"=>db.PurchaseInvoices.Where(x=>x.Id==id).Select(x=>x.Number).SingleOrDefaultAsync(ct),
  "PurchaseReceipt"=>db.PurchaseReceipts.Where(x=>x.Id==id).Select(x=>x.Number).SingleOrDefaultAsync(ct),
  "PurchaseCorrection"=>db.PurchaseCorrections.Where(x=>x.Id==id).Select(x=>x.Number).SingleOrDefaultAsync(ct),
  "StockTransfer"=>db.StockTransfers.Where(x=>x.Id==id).Select(x=>x.Number).SingleOrDefaultAsync(ct),
  "BranchExpense"=>db.BranchExpenses.Where(x=>x.Id==id).Select(x=>x.Number).SingleOrDefaultAsync(ct),
  "StakeholderExpense"=>db.StakeholderExpenses.Where(x=>x.Id==id).Select(x=>x.Number).SingleOrDefaultAsync(ct),
  "WithdrawalRequest"=>db.WithdrawalRequests.Where(x=>x.Id==id).Select(x=>x.Number).SingleOrDefaultAsync(ct),
  "DailyClosing"=>db.DailyClosings.Where(x=>x.Id==id).Select(x=>x.Number).SingleOrDefaultAsync(ct),
  "GoodsRequest"=>db.GoodsRequests.Where(x=>x.Id==id).Select(x=>x.Number).SingleOrDefaultAsync(ct),
  "SalesInvoice"=>db.SalesInvoices.Where(x=>x.Id==id).Select(x=>x.Number).SingleOrDefaultAsync(ct),
  "SalesReturn"=>db.SalesReturns.Where(x=>x.Id==id).Select(x=>x.Number).SingleOrDefaultAsync(ct),
  _=>Task.FromResult<string?>(null)};
 public static string Label(string t)=>t switch{"BulkPriceChange"=>"اعتماد أسعار جماعية","ApplicationUser"=>"حساب مستخدم","IdentityUserRole"=>"أدوار مستخدم","IdentityRole"=>"دور نظام","PurchaseCurrencySnapshot"=>"اعتماد عملة فاتورة شراء","PurchaseInvoice"=>"فاتورة مشتريات","StockTransfer"=>"تحويل مخزون","BranchExpense"=>"مصروف فرع","StakeholderExpense"=>"مصروف مالك","BranchProductPrice"=>"سعر منتج","PriceProtection"=>"رفض سعر دون الحد الآمن","UsdPricingActivation"=>"تفعيل الأسعار بالدولار","ExchangeRate"=>"اعتماد سعر الصرف","ManagerLedgerEntry"=>"مستحقات مدير الفرع","ManagerProfitShare"=>"حصة مدير","StockAdjustment"=>"تسوية مخزون","Product"=>"منتج","ProductPhoto"=>"صورة منتج","Category"=>"تصنيف","SalesInvoice"=>"فاتورة بيع","SalesInvoiceLine"=>"بند بيع","Access"=>"دخول وصلاحيات","BranchWatch"=>"متابعة الفروع","AuditExport"=>"تصدير سجل التدقيق","MonthClose"=>"إقفال شهر","MonthCloseShare"=>"تقسيم صافي الفرع عند إقفال الشهر","SupplierPayment"=>"دفعة لمورّد","BranchFinanceAccount"=>"حساب مالي لمدير فرع","Supplier"=>"مورّد","Branch"=>"فرع","InventoryLocation"=>"موقع مخزون","SalesReturn"=>"مرتجع مبيعات","DailyClosing"=>"إقفال يومي","WithdrawalRequest"=>"طلب سحب","GoodsRequest"=>"طلب بضاعة","PendingOfflineSale"=>"بيع معلّق بدون اتصال","PurchaseCorrection"=>"تصحيح فاتورة مشتريات","PurchaseReceipt"=>"استلام مشتريات","PurchaseCurrency"=>"عملة شراء","HeldCashMovement"=>"حركة أمانة نقدية","RegisterPolicy"=>"سياسة الكاشير","BranchRequest"=>"طلب فرع","ApplicationUserBranch"=>"ربط مستخدم بفرع","StockMovement"=>"حركة مخزون",_=>t};
 public static string ActionLabel(string a)=>a switch{"Added"=>"إضافة","Modified"=>"تعديل","Deleted"=>"حذف","LoginSucceeded"=>"دخول ناجح","PasswordReset"=>"كلمة مرور مؤقتة","PasswordChanged"=>"تغيير كلمة المرور","LoginFailed"=>"تعذر الدخول","LoggedOut"=>"خروج","Denied"=>"رفض الوصول","RejectedBelowFloor"=>"تنبيه مالي","Exported"=>"تصدير","ClosingOverdue"=>"فرع لم يقفل يومه","RegisterOffline"=>"كاشير غير متصل منذ أكثر من يوم",_=>a};
 // Read the state of this event, not the current state of the document:
 // the dispatcher can process several transitions after the transfer has completed.
 internal static T? StatusAfter<T>(AuditEvent a) where T:struct,Enum
 {
     using var json=JsonDocument.Parse(a.ChangesJson);
     if(json.RootElement.ValueKind!=JsonValueKind.Object ||
        !json.RootElement.TryGetProperty("Status",out var change) ||
        change.ValueKind!=JsonValueKind.Object || !change.TryGetProperty("after",out var after))return null;
     return Enum.TryParse<T>(after.ToString(),true,out var value)&&Enum.IsDefined(value)?value:null;
 }
 public static async Task<Dictionary<Guid,string>> Targets(AppDbContext db,AuditEvent a,CancellationToken ct)
 {
     var routes=new Dictionary<string,string> { [AppRoles.SystemAuditor]="/audit" };
     var branchIds=new List<Guid>();
     var branchLink=Link(a);
     void Finance(string link){routes[AppRoles.FinanceManager]=link;}
     void OwnBranch(){if(a.BranchId is Guid id) branchIds.Add(id);}
     switch(a.EntityType)
     {
         case "StockTransfer" when Guid.TryParse(a.EntityId,out var tid):
             var places=await db.StockTransfers.Where(t=>t.Id==tid)
                 .Select(t=>new{Source=t.SourceLocation.BranchId,Destination=t.DestinationLocation.BranchId,t.FinalLocationId}).SingleOrDefaultAsync(ct);
             if(places is null)break;
             void Endpoint(Guid? id){if(id is Guid b)branchIds.Add(b);else routes[AppRoles.WarehouseOperator]=branchLink;}
             bool financeApproved=Assigned(a,"FinanceReviewerId"), centralApproved=Assigned(a,"CentralReviewerId");
             if(centralApproved) Endpoint(places.Source);
             else if(financeApproved && places.Source!=null && places.Destination==null) routes[AppRoles.WarehouseOperator]="/transfer-reviews";
             else if(financeApproved) Endpoint(places.Source);
             switch(StatusAfter<StockTransferStatus>(a)){
                 case StockTransferStatus.InTransit: Endpoint(places.Destination);break;
                 case StockTransferStatus.ReturnRequested: Endpoint(places.Source);break;
                 case StockTransferStatus.Received: Endpoint(places.Source);
                     // BR-TRF: shortage or damage at receipt is the owner's loss, and a surplus needs a corrective transfer, so finance hears of both.
                     if(await db.StockTransferLines.AnyAsync(l=>l.StockTransferId==tid && l.ShortQuantity+l.DamagedQuantity+l.SurplusQuantity>0,ct)) Finance(branchLink);
                     break;
                 case StockTransferStatus.Returned: Endpoint(places.Destination);break;
                 case StockTransferStatus.Draft:
                     if(places.Source!=places.Destination && !financeApproved && (places.Destination!=null || places.FinalLocationId!=null)) Finance("/transfer-reviews");
                     break;
                 case StockTransferStatus.Cancelled: Endpoint(places.Source);break;
             }
             break;
         case "PurchaseInvoice" when Guid.TryParse(a.EntityId,out var invoiceId):
             if(a.Action=="Added") Finance("/purchase-costs/"+invoiceId);
             else if(ReviewDecision(a).HasValue) routes[AppRoles.PurchasingManager]=branchLink;
             if(StatusAfter<PurchaseInvoiceStatus>(a)==PurchaseInvoiceStatus.Posted &&
                await db.PurchaseInvoices.AnyAsync(i=>i.Id==invoiceId && i.InventoryLocation.BranchId==null,ct))
                 routes[AppRoles.WarehouseOperator]=branchLink;
             // A short delivery: purchasing follows it up with the supplier and finance closes it if the supplier confirms.
             if(StatusAfter<PurchaseInvoiceStatus>(a)==PurchaseInvoiceStatus.PartiallyReceived){ routes[AppRoles.PurchasingManager]=branchLink; Finance(branchLink); }
             break;
         case "BranchRequest":
             if(a.Action=="Added") Finance("/branch-requests");
             else if(a.BranchId.HasValue) OwnBranch();
             else routes[AppRoles.WarehouseOperator]="/branch-requests";
             break;
         // Batch 6 (BR notifications): the side that must act next is told; the branch hears the answer.
         // BRD section 7: a branch that did not close its day, or a cashier silent for over a day, goes to the owner (finance).
         case "BranchWatch":
             Finance("/branch-monitor");break;
         case "DailyClosing":
             if(StatusAfter<DailyClosingStatus>(a)==DailyClosingStatus.Submitted) Finance(branchLink);
             else if(StatusAfter<DailyClosingStatus>(a) is DailyClosingStatus.Confirmed or DailyClosingStatus.Returned) OwnBranch();
             break;
         case "WithdrawalRequest":
             if(StatusAfter<WithdrawalStatus>(a)==WithdrawalStatus.Pending) Finance(branchLink);
             else if(StatusAfter<WithdrawalStatus>(a) is WithdrawalStatus.Approved or WithdrawalStatus.Rejected) OwnBranch();
             else if(StatusAfter<WithdrawalStatus>(a)==WithdrawalStatus.Cancelled) Finance(branchLink);
             break;
         case "GoodsRequest":
             switch(TextAfter(a,"Status")){
                 case "Open": Finance(branchLink); routes[AppRoles.WarehouseOperator]=branchLink; break;
                 case "Fulfilled": case "Rejected": OwnBranch(); break;
                 case "Cancelled": Finance(branchLink); break;
             }
             break;
         case "PendingOfflineSale":
             if(TextAfter(a,"Status")=="Pending") Finance(branchLink);
             if(TextAfter(a,"Status") is not null) OwnBranch();
             break;
         case "BranchExpense":case "ManagerLedgerEntry":
             Finance(branchLink);OwnBranch();break;
         case "StakeholderExpense":
             routes[AppRoles.FinanceManager]=branchLink;break;
         case "PriceProtection":Finance("/usd-pricing");OwnBranch();break;
         case "BulkPriceChange":case "ExchangeRate":case "UsdPricingActivation":Finance(branchLink);break;
         case "BranchProductPrice":Finance("/usd-pricing");OwnBranch();break;
         case "ApplicationUser" when a.Action=="Modified" && !a.ChangesJson.Contains("\"IsActive\"") && !a.ChangesJson.Contains("\"LockoutEnd\""):
             break;
         case "ApplicationUser":case "IdentityUserRole":case "IdentityRole":
             routes[AppRoles.SystemAdmin]=a.EntityType=="IdentityRole"?"/notifications":"/users";break;
     }
     if(a.EntityType=="BranchExpense" && Guid.TryParse(a.EntityId,out var expenseId) &&
        await db.BranchExpenses.AnyAsync(e=>e.Id==expenseId && db.BranchRequests.Any(r=>r.Id==e.ClientExpenseId),ct))
         return new();
     var needed=routes.Keys.ToList();
     if(branchIds.Count!=0)needed.Add(AppRoles.BranchManager);
     var membershipRoles=from m in db.UserRoles join role in db.Roles on m.RoleId equals role.Id select new{m.UserId,role.Name};
     var owners=membershipRoles.Where(x=>x.Name==AppRoles.Stakeholder).Select(x=>x.UserId);
     var allowed=OwnerAccess.OperationalRoles.Append(AppRoles.Stakeholder).ToArray();
     var unsupported=membershipRoles.Where(x=>!allowed.Contains(x.Name!)).Select(x=>x.UserId);
     var candidates=await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id
         join u in db.Users on ur.UserId equals u.Id
         where u.IsActive && needed.Contains(r.Name!) && !(owners.Contains(u.Id) && unsupported.Contains(u.Id)) &&
           (r.Name!=AppRoles.BranchManager || db.UserBranchAssignments.Any(b=>b.UserId==u.Id && b.Branch.IsActive && branchIds.Contains(b.BranchId)))
         select new {u.Id,Role=r.Name!}).ToListAsync(ct);
     // One card per person. Prefer an actionable link over the audit fallback.
     return candidates.GroupBy(c=>c.Id).ToDictionary(g=>g.Key,g=>g.OrderBy(c=>c.Role==AppRoles.SystemAuditor?2:
         c.Role==AppRoles.FinanceManager||c.Role==AppRoles.Stakeholder?0:1).ThenBy(c=>c.Role)
         .Select(c=>c.Role==AppRoles.BranchManager?branchLink:routes[c.Role]).First());
 }
}
