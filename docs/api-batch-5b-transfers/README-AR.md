# الدفعة 5ب: التحويلات وطلبات البضاعة

القواعد: BR-TRF (التحويل المباشر بين الفروع، الاعتماد التلقائي، النقص والتلف عند الاستلام، طلب البضاعة).
تعتمد على الدفعة 5أ (PR 7) وتُدمج بعدها.

## التحويل المباشر بين فرعين
- مدير الفرع يرسل من مخزن فرعه إلى مخزن فرع آخر مباشرة، دون المرور بالمخزن المركزي.
- يحتاج **اعتمادًا واحدًا من المالية** قبل الشحن، ومعه أسعار الفرع المستقبِل (Base / Minimum / Suggested بالدولار) عبر
  `POST /api/transfer-reviews/{id}/finance`. يظهر في `GET /api/transfer-reviews/finance`.
- المسار القديم عبر المركزي (`FinalLocationId`) باقٍ ولم يُحذف.
- التكلفة تنتقل بمتوسط الفرع المرسِل عند الشحن.

## الاعتماد التلقائي
- إن كان المنشئ يحمل دور `FinanceManager` وأرسل `Prices` مع `POST /api/stock-transfers`، يُعتمد التحويل فور إنشائه.
- إرسال `Prices` من غير المالية يُرفض (403).

## النقص والتلف عند الاستلام
- الاستلام مرة واحدة كما هو. `POST /api/stock-transfers/{id}/receive` يقبل الآن جسمًا اختياريًا:
  `{ "note": "...", "lines": [{ "stockTransferLineId": "...", "shortQuantity": 1, "damagedQuantity": 1 }] }`
- يدخل المخزن `الكمية − النقص − التالف` فقط. الملاحظة مطلوبة عند وجود نقص أو تلف.
- **على المالك:** تقرير المالك (كل الفروع) يعرض `TransferLossUsd` بتكلفة الشحن بالدولار، و`GrossProfitUsdAfterAdjustments` بعد تصحيحات الشراء وخسارة التحويل.
- لا يمس صافي أي فرع. وبعد تأكيد الاستلام يصير أي تلف لاحق على المدير.
- بنود التحويل تعرض `ShortQuantity` و`DamagedQuantity` و`ReceivedQuantity`، والتحويل يعرض `ReceiptNote`.

## طلب البضاعة
- `POST /api/branches/{branchId}/goods-requests`: مدير الفرع، بأصناف وكميات وملاحظة اختيارية.
- `GET /api/branches/{branchId}/goods-requests?status=`: مدير الفرع، والمالية والمخزن.
- `GET /api/goods-requests?status=Open`: المالية والمخزن.
- `POST /api/goods-requests/{id}/cancel`: المدير، مع سبب.
- `POST /api/goods-requests/{id}/reject`: المالية أو المخزن، مع سبب.
- `POST /api/goods-requests/{id}/fulfil` مع `stockTransferId`: يربط الطلب بتحويل ذاهب إلى فرع الطلب.
- الحالات: `Open`، `Fulfilled`، `Rejected`، `Cancelled`. نفس الواجهة تخدم الويب والكاشير.

## قاعدة البيانات
- Migration: `TransfersGoodsRequests`.
  - `StockTransferLines.ShortQuantity` و`DamagedQuantity`.
  - `StockTransfers.ReceiptNote` و`ReceivedByUserId`.
  - جدولا `GoodsRequests` و`GoodsRequestLines`.
