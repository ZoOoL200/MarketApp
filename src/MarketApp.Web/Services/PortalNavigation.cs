using System.Security.Claims;
namespace MarketApp.Web.Services;
public static class PortalNavigation
{
public sealed record Item(string Url,string Label,string Description,string Roles);
public static readonly Item[] Items=[
new("approvals","صندوق الموافقات","السحوبات والإقفالات وطلبات البضاعة بانتظار قرارك","FinanceManager"),
new("branch-monitor","متابعة الفروع","مبيعات اليوم والنقد في الدرج والاتصال والإقفال لكل فرع","FinanceManager"),
new("stock","المخزون","أرصدة كل صنف في المخزن المركزي والفروع","Stakeholder,WarehouseOperator"),
new("price-board","المنتجات والأسعار","سعر الأساس والحد الأدنى والتكلفة والمخزون لكل فرع","FinanceManager"),
new("supplier-accounts","الموردون","رصيد كل مورّد بعملته وتسجيل الدفعات","FinanceManager"),
new("my-requests","طلباتي","طلبات السحب والبضاعة والإقفالات المرسلة للمالك","BranchManager"),
new("branch-stock","مخزون الفرع","كميات الفرع والحد الأدنى والقادم في الطريق","BranchManager"),
new("purchase-receiving","استلام المشتريات","عدّ كميات فواتير الشراء وتأكيد استلامها","WarehouseOperator"),
new("closings","الإقفالات والتوريد","إقفالات الفروع وما يورَّد وحالة تأكيدها","FinanceManager"),
new("products","بطاقات الأصناف","الصور والتصنيفات وحالة المنتجات","Stakeholder,PurchasingManager,WarehouseOperator,BranchManager"),
new("categories","التصنيفات","تنظيم المنتجات","Stakeholder,PurchasingManager"),
new("suppliers","بيانات الموردين","بيانات الموردين والاتصال","Stakeholder,PurchasingManager"),
new("purchase-invoices","المشتريات","ترحيل المشتريات واستلامها في المخزن المركزي","Stakeholder,PurchasingManager,WarehouseOperator"),
new("branch-requests","طلبات الفروع والتالف","الجرد والمصروفات والتالف ومهلة البيع","FinanceManager,WarehouseOperator"),
new("transfer-reviews","اعتماد التحويلات","مراجعة المالية وقبول المركزي","FinanceManager,WarehouseOperator"),
new("stock-transfers","التحويلات","الشحن والاستلام والإرجاع","Stakeholder,WarehouseOperator,BranchManager"),
new("stock-balances","أرصدة المواقع","الكميات المتاحة حسب الموقع","Stakeholder,WarehouseOperator,BranchManager"),
new("stock-movements","حركة المخزون","سجل حركة المنتجات","Stakeholder,WarehouseOperator,BranchManager"),
new("pricing","الأسعار","الأساس والحد الأدنى للبيع","FinanceManager,BranchManager"),
new("sales","المبيعات والمرتجعات","الفواتير والمنتجات المرتجعة","Stakeholder,FinanceManager,BranchManager"),
new("branch-expenses","مصروفات الفروع","رواتب البائعين والمصروفات التشغيلية","FinanceManager,BranchManager"),
new("stakeholder-expenses","مصروفات المالك","سجل الإيجار ومصروفات المالك المستقلة","FinanceManager"),
new("sales-reports","تقارير المبيعات","مبيعات الفرع اليومية والشهرية والمرتجعات","FinanceManager,BranchManager"),
new("product-reports","تقارير المنتجات","تحليل المنتجات والتصنيفات والفروع عبر الفترات","FinanceManager,BranchManager"),
new("reports","الأرباح والتقارير","نتائج المبيعات حسب الفترة والفرع","FinanceManager,BranchManager"),
new("stock-adjustments","تسويات الجرد","تصحيح فروق الكميات مع السبب","Stakeholder,WarehouseOperator,BranchManager"),
new("accounting","تكلفة المخزون","استكمال التكاليف الافتتاحية الناقصة","FinanceManager"),
new("branches","الفروع","إدارة فروع المؤسسة","Stakeholder,SystemAdmin"),
new("inventory-locations","المخازن ومواقع التخزين","إدارة المخازن ومواقع الفروع","Stakeholder,WarehouseOperator,BranchManager"),
new("users","المستخدمون","الحسابات والصلاحيات والفروع","SystemAdmin"),
new("notifications","الإشعارات","التنبيهات والمتابعة","SystemAdmin,Stakeholder,PurchasingManager,WarehouseOperator,BranchManager,FinanceManager,SystemAuditor"),
new("audit","سجل التدقيق","تاريخ العمليات ومراجعتها","SystemAuditor"),
new("manager-ledger","مستحقات المدير","اعتماد الثلث وتوثيق الصرف والرصيد المتبقي","FinanceManager,BranchManager"),
new("purchase-costs","مراجعة المشتريات","اعتماد فواتير الشراء أو إعادتها للمشتريات","FinanceManager"),
new("bulk-pricing","التسعير الجماعي","معاينة واعتماد أسعار تصنيف أو جميع المنتجات","FinanceManager"),
new("usd-pricing","الأسعار بالدولار","معاينة التفعيل وإدارة مراجع الأسعار","FinanceManager"),
new("exchange-rates","سعر الصرف","اعتماد الدولار بالجنيه وسجل التغييرات","FinanceManager"),
new("finance-reports","المراجعة المالية","تقارير مالية لجميع الفروع","FinanceManager"),
new("account","حسابي","بيانات الحساب وتأكيد البريد","SystemAdmin,Stakeholder,PurchasingManager,WarehouseOperator,BranchManager,FinanceManager,SystemAuditor")];
public static IEnumerable<Item> For(ClaimsPrincipal user)=>Items.Where(x => x.Roles.Split(',').Any(MarketApp.Application.Common.Security.OwnerAccess.Effective(user).IsInRole));
}
