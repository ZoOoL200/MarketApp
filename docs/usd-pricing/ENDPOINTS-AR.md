# نقاط الوصول الجديدة

الجذر: `/api/finance/usd-pricing`، JWT مطلوب. المسموح: Stakeholder أو FinanceManager. SystemAdmin وSystemAuditor والمدير والبائع لا يحصلون على قيم الدولار بهذه النقاط.

| الطريقة والرابط | الغرض | المدخلات | المخرجات والسيناريو |
|---|---|---|---|
| GET /status | حالة التفعيل | لا شيء | isActive وactivation؛ راجعها بعد انقطاع الاتصال |
| GET /preview | معاينة كل الأسعار | لا شيء | exchangeRateId، sdgPerUsd، previewHash، rows[]، canActivate؛ لا تعدل بيانات |
| POST /activate | التحويل مرة واحدة | clientOperationId (GUID جديد للعملية)، exchangeRateId وpreviewHash من المعاينة | عدد الأسعار وتاريخ التفعيل؛ إعادة نفس الطلب تعيد نفس النتيجة |
| PUT /prices/{id} | تعديل سعر موجود بالدولار | expectedRevision، exchangeRateId، baselineUsd، minimumUsd، reason (3–500 حرف) | سجل السعر بعد التعديل؛ إصدارات قديمة ترفض |

`rows[]`: id، branchId/name، productId/name، categoryId/name، revision، baselineSdg، minimumSdg، baselineUsd، minimumUsd، convertedBaselineSdg، convertedMinimumSdg، issue. العملات قد تكون null عند عدم تحديد السعر. لا يمكن حذف سعر موجود بإرسال null. يجب الحد الأدنى ≥ الأساس.

`activation`: clientOperationId، exchangeRateId، convertedPrices، activatedAtUtc.

اعتماد سعر الصرف عبر النقطة القائمة يحدث الأسعار فقط بعد التفعيل. أي تجاوز للنطاق يرفض اعتماد الصرف والأسعار معاً.

| الحالة | المعنى |
|---|---|
| 200 | نجاح أو إعادة تفعيل بنفس معرف الطلب ومحتواه |
| 400 | مدخلات غير صحيحة |
| 401 | يلزم تسجيل دخول صالح |
| 403 | دور غير مخول |
| 404 | السعر غير موجود |
| 409 | معاينة/إصدار/صرف قديم، تفعيل سابق مختلف، سعر مخالف، أو تجاوز النطاق |

قيم BranchPriceChangeType الجديدة: UsdActivation=4، ExchangeRateChange=5، UsdManual=6. القيم السابقة باقية دون تغيير.
