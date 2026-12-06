# واجهات التسعير الجماعي

تتطلب JWT وصلاحية Stakeholder أو FinanceManager. باقي الأدوار منفردة ممنوعة، بما فيها SystemAdmin وSystemAuditor. كل النتائج المالية `no-store`.

المسار الأساسي: `/api/finance/bulk-pricing`.

| الطريقة والمسار | الغرض | المدخلات | المخرجات / السيناريو |
|---|---|---|---|
| GET `/options` | خيارات نطاق التعديل | لا شيء | `categories[]`, `branches[]` من سجلات الأسعار النشطة الموجودة |
| POST `/preview` | معاينة دون كتابة | `BulkPriceSelection` | `exchangeRateId`, `sdgPerUsd`, `previewHash`, `rows[]`, `changedCount`, `canApply` |
| POST `/apply` | اعتماد جميع نتائج المعاينة | `clientOperationId`, `exchangeRateId`, `previewHash`, `selection`, `reason` | سجل اعتماد ثابت بالأسعار السابقة والجديدة؛ يعاد نفسه عند تكرار الطلب |
| GET `/operations?page=1` | سجل العمليات | رقم الصفحة 1..1000000 | `PagedResult<BulkPriceSummary>`؛ 25 عملية/صفحة، الأحدث أولاً |
| GET `/operations/{id}` | تفاصيل واعتماد عملية أو التحقق بعد انقطاع الرد | معرّف العملية | `BulkPriceReceipt`؛ 404 إن لم تسجل بعد |

## Selection

```json
{
  "categoryId": null,
  "branchId": null,
  "mode": "Percentage",
  "value": 10
}
```

| الحقل | القيم والقواعد |
|---|---|
| `categoryId` | GUID تصنيف أو null لكل التصنيفات؛ Empty GUID غير مقبول |
| `branchId` | GUID فرع أو null لكل الفروع النشطة؛ Empty GUID غير مقبول |
| `mode` | النص الحساس للحروف `Percentage` أو `FixedUsd` فقط، وليس رقماً |
| `value` في Percentage | أكبر من -100 وحتى 10000؛ لا يقبل صفر؛ حتى 4 منازل عشرية |
| `value` في FixedUsd | من صفر إلى 10^15؛ حتى 12 منزلة؛ يخضع أيضاً لفحص الأساس وحد التحويل |

الحد المحلي مليار جنيه للوحدة. الدولار يقرب إلى 12 منزلة، والجنيه إلى 4، بطريقة AwayFromZero. التحويل الموجب الذي يصبح صفراً بسبب الدقة يرفض. سطر لا يتغير لا تزداد نسخته ولا يسجل له تاريخ جديد؛ إن لم يتغير أي سطر فلا تُقبل العملية.

## Apply

أرسل `selection` كما عاينتها، و`previewHash` و`exchangeRateId` من رد المعاينة، وGUID جديداً لـ`clientOperationId` وسبباً من 3 إلى 400 حرف. لا ترسل rows معدلة من المتصفح؛ الخادم يعيد تحميل الأسعار وحساب المعاينة. لا تغير GUID أو محتوى الطلب عند إعادة المحاولة.

## محتوى rows[]

| الحقول | معناها |
|---|---|
| `priceId`, `productId`, `productName` | سجل السعر والمنتج |
| `categoryId`, `categoryName`, `branchId`, `branchName` | نطاق السطر |
| `revision` | نسخة السعر قبل التعديل؛ تتقدم بواحد للأسطر المتغيرة عند الاعتماد |
| `baselineUsd` | أساس الحماية دون تعديل |
| `oldMinimumUsd`, `oldMinimumSdg` | سعر البيع قبل العملية |
| `newMinimumUsd`, `newMinimumSdg` | السعر المقترح أو المعتمد وقت العملية |
| `changed` | هل سيغير هذا السطر مرجع الدولار؟ |
| `issue` | سبب يمنع اعتماد المجموعة أو null |

`BulkPriceReceipt` يضيف: `clientOperationId`, `appliedAtUtc`, `appliedByUserId`, `exchangeRateId`, `sdgPerUsd`, `selection`, `reason`, `changedCount`, `rows[]`.

## حالات الاستجابة

| الرمز | المعنى |
|---|---|
| 200 | نجاح القراءة/المعاينة/الاعتماد أو إعادة نفس الطلب |
| 400 | مدخلات غير صالحة |
| 401 | يلزم تسجيل الدخول |
| 403 | دور غير مخول أو حساب غير متاح |
| 404 | لم يسجل معرّف العملية بعد؛ قد يظل طلب آخر قيد التنفيذ |
| 409 | تغيّر المعاينة/الصرف، تعارض متزامن، عدم التفعيل، سعر غير آمن أو خارج النطاق، عدد أكبر من 5000، أو لا توجد تغييرات |
| 429 / 5xx / انقطاع الاتصال | لا تفترض أن العملية فشلت؛ تحقق من المعرف وأعد الطلب نفسه عند الحاجة |
