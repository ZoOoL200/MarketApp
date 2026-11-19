# نقاط وصول عملة المشتريات

الجذر `/api/finance/purchase-costs` — JWT مطلوب. الأدوار: Stakeholder أو FinanceManager.

| الطريقة والرابط | الغرض | المدخلات | المخرجات / السيناريو |
|---|---|---|---|
| GET / | قائمة ومراجعة الفواتير | PageNumber، PageSize (1–100)، Search (رقم/مورد، حتى 100 حرف)، From/To (yyyy-MM-dd، شامل)، PendingOnly | items[]، totalCount، pageNumber، pageSize |
| GET /{id} | تكلفة فاتورة محددة | معرف الفاتورة | invoice، sdgPerUsd، rateSource، exchangeRateId، capturedAtUtc، approvedByUserId، reason، clientOperationId، lines[] |
| POST /{id}/approve-currency | اعتماد الصرف التاريخي لمسودة تنتظر المالية | clientOperationId: GUID؛ sdgPerUsd موجب حتى 6 منازل وبحد مليار؛ reason: 3–1000 حرف | تفاصيل الفاتورة بعد الحفظ؛ إعادة نفس الطلب تعيد النتيجة |

invoice/items[]: id، number، supplierName، invoiceDate، status، currencyStatus، totalSdg، totalUsd. قيم الدولار null تعني «غير متاح»، وليست صفراً.

lines[]: id (معرف بند الفاتورة)، lineNumber، productId، productName، quantity، unitCostSdg، unitCostUsd. إجمالي البند = quantity × unitCost لكل عملة.

| الحقل | القيم الكاملة |
|---|---|
| status | Draft، Posted، Received |
| currencyStatus | LegacySdg (قبل التفعيل)، PendingApproval (بانتظار المالية)، Captured (الصرف محفوظ) |
| rateSource | CurrentApproved (السعر المعتمد عند التسجيل؛ DB=1)، HistoricalManual (اعتماد المالية؛ DB=2)، null للفواتير غير الموثقة بالدولار |

نقاط المشتريات التشغيلية القائمة لا تستقبل قيمة الدولار أو الصرف من المشتريات؛ أضيف لها currencyStatus فقط. POST /api/purchase-invoices/{id}/post يرفض PendingApproval بحالة 409. الاستلام يبقى للمخزن المركزي.

| HTTP | التفسير |
|---|---|
| 200 | قراءة/اعتماد ناجح أو إعادة نفس الاعتماد |
| 400 | مدخلات غير صحيحة |
| 401 / 403 | تسجيل دخول مطلوب / صلاحية مرفوضة |
| 404 | فاتورة غير موجودة |
| 409 | اعتماد سابق مختلف، فاتورة غير مؤهلة، تعارض متزامن أو قيمة لا يمكن حفظها بالدقة المدعومة |
