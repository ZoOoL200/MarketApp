# واجهات تقارير المنتجات

تحتاج Bearer token صالحاً ودور Stakeholder أو FinanceManager أو BranchManager. النطاق محسوب من المستخدم الحالي؛ لا يمكن تمرير هوية مستخدم للحصول على صلاحياته.

| الطريقة والمسار | الغرض | المدخلات | المخرجات | السيناريو |
|---|---|---|---|---|
| GET `/api/product-reports/options` | خيارات الفلاتر | لا شيء | canViewFinancials، branches[]، categories[]؛ كل خيار id/name | فتح الصفحة |
| GET `/api/product-reports/products` | البحث في المنتجات المباعة ضمن النطاق | branchId?، categoryId?، Search?، PageNumber=1، PageSize=25 | items[]: id/name/sku، totalCount، pageNumber، pageSize | اختيار منتج واحد |
| GET `/api/product-reports` | إنشاء تقرير قراءة | الجدول التالي | الإجماليات والصفوف والفترات | تحليل منتج أو تصنيف أو فرع |

## معاملات التقرير

| المعامل | القيمة |
|---|---|
| FromUtc | إلزامي، ISO UTC ينتهي بـ Z، مشمول |
| ToUtc | إلزامي، ISO UTC ينتهي بـ Z، غير مشمول؛ بعد البداية وبفارق لا يتجاوز 366 يوماً |
| BranchId | GUID اختياري؛ بدونه كل الفروع المسموحة |
| CategoryId | GUID اختياري للتصنيف الحالي |
| ProductId | GUID اختياري لمنتج بعينه |
| Search | بحث جزئي في الاسم أو SKU، حتى 100 حرف؛ يتقاطع مع باقي الفلاتر |
| GroupBy | `Product` (افتراضي)، `Category`، `Branch` فقط |
| Period | `Day`، `Week`، `Month` (افتراضي) فقط؛ للتقرير السنوي استخدم فترة سنة وMonth |
| PageNumber | 1 إلى 1000000؛ الافتراضي 1 |
| PageSize | 1 إلى 100؛ الافتراضي 25 |

التواريخ بين عامي 2000 و2100 وفق التحقق، وواجهة الويب تسمح بأيام حتى نهاية 2099. لا يوجد حد 30 يوماً لهذه الواجهة. البحث في المنتجات يستخدم نفس حدود الصفحة والبحث.

مثال: `/api/product-reports?FromUtc=2026-01-01T00:00:00Z&ToUtc=2027-01-01T00:00:00Z&GroupBy=Product&Period=Month&PageNumber=1&PageSize=25`

## بنية النتيجة

| الحقل | المعنى |
|---|---|
| fromUtc / toUtc / generatedAtUtc | فترة التقرير ووقت الاستخراج |
| totals | soldQuantity، returnedQuantity، restockedQuantity، salesRevenueSdg، refundsSdg، netRevenueSdg، netBaselineSdg، branchGrossProfitSdg |
| hasProductFilter | هل حُدد منتج أو تصنيف أو بحث؟ |
| branchExpensesSdg / branchNetProfitSdg | مصروفات وصافي الفروع ضمن النطاق؛ null عند فلتر المنتج/التصنيف/البحث |
| rows[] | id، name، sku للمنتج، totals؛ مصروفات وصافي الصف فقط عند GroupBy=Branch دون فلتر منتج |
| totalCount / pageNumber / pageSize | عدد المجموعات ومعلومات صفحة الصفوف؛ الإجماليات تغطي جميع المجموعات |
| periods[] | fromUtc، toUtc، totals، branchExpensesSdg، branchNetProfitSdg لكل فترة؛ تشمل الفترات الخالية |
| financials | netPurchaseCostSdg، ownerBaseMarginSdg، missingCostEntries؛ يظهر في الجذر والصفوف والفترات للمالك ومسؤول المالية فقط؛ الحقل محذوف من استجابة مدير الفرع |

النتيجة لا تحتوي ثلث المدير أو الرصيد المتاح أو السحوبات؛ هذه في دفتر المستحقات. مبالغ null تعني غير متاح وليست صفراً.

| الحالة | الدلالة |
|---|---|
| 200 | تقرير أو خيارات ناجحة؛ النطاق الخالي يعيد بيانات خالية |
| 400 | فترة أو معامل غير صالح |
| 401 | غير مسجل أو جلسة غير صالحة |
| 403 | الدور غير مسموح، أو مدير يطلب فرعاً خارج نطاقه |
| 404 | حساب مالي يطلب فرعاً غير موجود |
| 409 | أكثر من 50000 مجموعة؛ ضيّق النطاق |
