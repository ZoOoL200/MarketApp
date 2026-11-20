using MarketApp.Application.Common.Security;
using MarketApp.Domain.Entity.Monitoring;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Monitoring;
public static class NotificationRouting
{
 public static bool NeedsDelivery(AuditEvent a)=>true;
 public static bool IsImportant(AuditEvent a)=>a.Severity!="Information"||a.EntityType is "PurchaseInvoice" or "StockTransfer" or "BranchExpense" or "StakeholderExpense" or "StockAdjustment";
 public static string Link(AuditEvent a)=>a.EntityType switch{"BulkPriceChange"=>"/bulk-pricing/"+a.EntityId,"PurchaseCurrencySnapshot" when Guid.TryParse(a.EntityId,out _)=>"/purchase-invoices/"+a.EntityId,"PurchaseInvoice" when Guid.TryParse(a.EntityId,out _)=>"/purchase-invoices/"+a.EntityId,"StockTransfer" when Guid.TryParse(a.EntityId,out _)=>"/stock-transfers/"+a.EntityId,"PriceProtection"=>"/pricing","UsdPricingActivation"=>"/usd-pricing","ExchangeRate"=>"/exchange-rates","ManagerLedgerEntry"=>"/manager-ledger","BranchExpense"=>"/branch-expenses","StakeholderExpense"=>"/stakeholder-expenses","BranchProductPrice"=>"/pricing",_=>"/notifications"};
 public static string Title(AuditEvent a)=>$"{Label(a.EntityType)} — {ActionLabel(a.Action)}";
 public static string Label(string t)=>t switch{"BulkPriceChange"=>"اعتماد أسعار جماعية","ApplicationUser"=>"حساب مستخدم","IdentityUserRole"=>"أدوار مستخدم","IdentityRole"=>"دور نظام","PurchaseCurrencySnapshot"=>"اعتماد عملة فاتورة شراء","PurchaseInvoice"=>"فاتورة مشتريات","StockTransfer"=>"تحويل مخزون","BranchExpense"=>"مصروف فرع","StakeholderExpense"=>"مصروف مالك","BranchProductPrice"=>"سعر منتج","PriceProtection"=>"رفض سعر دون الحد الآمن","UsdPricingActivation"=>"تفعيل الأسعار بالدولار","ExchangeRate"=>"اعتماد سعر الصرف","ManagerLedgerEntry"=>"مستحقات مدير الفرع","ManagerProfitShare"=>"حصة مدير","StockAdjustment"=>"تسوية مخزون","Product"=>"منتج","ProductPhoto"=>"صورة منتج","Category"=>"تصنيف","SalesInvoice"=>"فاتورة بيع","SalesInvoiceLine"=>"بند بيع","Access"=>"دخول وصلاحيات","AuditExport"=>"تصدير سجل التدقيق",_=>t};
 public static string ActionLabel(string a)=>a switch{"Added"=>"إضافة","Modified"=>"تعديل","Deleted"=>"حذف","LoginSucceeded"=>"دخول ناجح","LoginFailed"=>"تعذر الدخول","LoggedOut"=>"خروج","Denied"=>"رفض الوصول","RejectedBelowFloor"=>"تنبيه مالي","Exported"=>"تصدير",_=>a};
 public static async Task<List<Guid>> Recipients(AppDbContext db,AuditEvent a,CancellationToken ct){
  var roles=new List<string>{AppRoles.SystemAuditor};
  if(IsImportant(a))roles.Add(AppRoles.Stakeholder);
  if(a.EntityType is "BulkPriceChange" or "PurchaseInvoice" or "PurchaseCurrencySnapshot" or "BranchExpense" or "StakeholderExpense" or "BranchProductPrice" or "ManagerProfitShare" or "ManagerLedgerEntry" or "ExchangeRate" or "UsdPricingActivation" or "PriceProtection")roles.Add(AppRoles.FinanceManager);
  if(a.EntityType is "IdentityUserRole" or "IdentityRole")roles.Add(AppRoles.SystemAdmin);
  if(a.EntityType=="PurchaseCurrencySnapshot")roles.Add(AppRoles.PurchasingManager);
  if(a.EntityType=="PurchaseInvoice"){roles.Add(AppRoles.WarehouseOperator);roles.Add(AppRoles.PurchasingManager);}
  var branches=new List<Guid>();if(a.BranchId is Guid branch)branches.Add(branch);
  if(a.EntityType=="StockTransfer"&&Guid.TryParse(a.EntityId,out var transfer)){
   var locations=await db.StockTransfers.Where(x=>x.Id==transfer).Select(x=>new{Source=x.SourceLocation.BranchId,Destination=x.DestinationLocation.BranchId}).SingleOrDefaultAsync(ct);
   if(locations is not null){if(locations.Source is Guid source)branches.Add(source);if(locations.Destination is Guid destination)branches.Add(destination);if(locations.Source is null||locations.Destination is null)roles.Add(AppRoles.WarehouseOperator);}
  }
  var ids=await(from ur in db.UserRoles join role in db.Roles on ur.RoleId equals role.Id join u in db.Users on ur.UserId equals u.Id where u.IsActive&&roles.Contains(role.Name!) select u.Id).Distinct().ToListAsync(ct);
  if(branches.Count>0)ids.AddRange(await(from b in db.UserBranchAssignments join ur in db.UserRoles on b.UserId equals ur.UserId join role in db.Roles on ur.RoleId equals role.Id join u in db.Users on ur.UserId equals u.Id where u.IsActive&&branches.Contains(b.BranchId)&&role.Name==AppRoles.BranchManager select u.Id).ToListAsync(ct));
  return ids.Distinct().ToList();
 }
}
