using System.Security.Claims;
namespace MarketApp.Web.Services;
public static class PortalNavigation
{
public sealed record Item(string Url,string Label,string Description,string Roles);
public static readonly Item[] Items=[
new("products","المنتجات","الصور والتصنيفات وحالة المنتجات","Stakeholder,PurchasingManager,WarehouseOperator,BranchManager"),
new("categories","التصنيفات","تنظيم المنتجات","Stakeholder,PurchasingManager"),
new("suppliers","الموردون","بيانات الموردين والاتصال","Stakeholder,PurchasingManager"),
new("purchase-invoices","المشتريات","ترحيل المشتريات واستلامها في المخزن المركزي","Stakeholder,PurchasingManager,WarehouseOperator"),
new("stock-transfers","التحويلات","الشحن والاستلام والإرجاع","Stakeholder,WarehouseOperator,BranchManager"),
new("stock-balances","المخزون","الكميات المتاحة حسب الموقع","Stakeholder,WarehouseOperator,BranchManager"),
new("stock-movements","حركة المخزون","سجل حركة المنتجات","Stakeholder,WarehouseOperator,BranchManager"),
new("pricing","الأسعار","الأساس وسعر البيع الموصى به","Stakeholder,BranchManager"),
new("sales","المبيعات والمرتجعات","الفواتير والمنتجات المرتجعة","Stakeholder,BranchManager"),
new("branch-expenses","مصروفات الفروع","رواتب البائعين والمصروفات التشغيلية","Stakeholder,FinanceManager,BranchManager"),
new("stakeholder-expenses","مصروفات المالك","سجل الإيجار ومصروفات المالك المستقلة","Stakeholder"),
new("product-reports","تقارير المنتجات","تحليل المنتجات والتصنيفات والفروع عبر الفترات","Stakeholder,FinanceManager,BranchManager"),
new("reports","الأرباح والتقارير","نتائج المبيعات حسب الفترة والفرع","Stakeholder,BranchManager"),
new("stock-adjustments","تسويات الجرد","تصحيح فروق الكميات مع السبب","Stakeholder,WarehouseOperator,BranchManager"),
new("accounting","تكلفة المخزون","استكمال التكاليف الافتتاحية الناقصة","Stakeholder"),
new("branches","الفروع","إدارة فروع المؤسسة","Stakeholder"),
new("inventory-locations","مواقع المخزون","إدارة المخازن ومواقع الفروع","Stakeholder,WarehouseOperator,BranchManager"),
new("users","المستخدمون","الحسابات والصلاحيات والفروع","Stakeholder"),
new("admin/stakeholders","حسابات الملاك","إنشاء حسابات الملاك وإدارة أدوارهم التشغيلية","SystemAdmin"),
new("notifications","الإشعارات","التنبيهات والمتابعة","SystemAdmin,Stakeholder,PurchasingManager,WarehouseOperator,BranchManager,FinanceManager,SystemAuditor"),
new("audit","سجل التدقيق","تاريخ العمليات ومراجعتها","Stakeholder,SystemAuditor"),
new("manager-ledger","مستحقات المدير","اعتماد الثلث وتوثيق الصرف والرصيد المتبقي","Stakeholder,FinanceManager,BranchManager"),
new("purchase-costs","عملة المشتريات","تكلفة الشراء واعتماد الصرف للفواتير السابقة","Stakeholder,FinanceManager"),
new("bulk-pricing","التسعير الجماعي","معاينة واعتماد أسعار تصنيف أو جميع المنتجات","Stakeholder,FinanceManager"),
new("usd-pricing","الأسعار بالدولار","معاينة التفعيل وإدارة مراجع الأسعار","Stakeholder,FinanceManager"),
new("exchange-rates","سعر الصرف","اعتماد الدولار بالجنيه وسجل التغييرات","Stakeholder,FinanceManager"),
new("finance-reports","المراجعة المالية","تقارير مالية لجميع الفروع","Stakeholder,FinanceManager"),
new("account","حسابي","بيانات الحساب وتأكيد البريد","SystemAdmin,Stakeholder,PurchasingManager,WarehouseOperator,BranchManager,FinanceManager,SystemAuditor")];
public static IEnumerable<Item> For(ClaimsPrincipal user)=>Items.Where(x=>x.Roles.Split(',').Any(user.IsInRole));
}
