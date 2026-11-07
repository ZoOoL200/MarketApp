# نقاط النهاية المضافة

جميعها تحت مصادقة JWT القائمة. لا ترسل رموز الدخول أو كلمات المرور ضمن صور الاختبار.

| الطريقة والرابط | الصلاحية | الإدخال | الناتج والغرض |
|---|---|---|---|
| GET /api/notifications | مستخدم مصادق | pageNumber, pageSize, filter=all/unread/archived | إشعارات الحساب فقط مع ترقيم |
| GET /api/notifications/counts | مستخدم مصادق | — | unread وunacknowledged |
| POST /api/notifications/{id}/{operation} | صاحب الإشعار | operation=read/acknowledge/archive/restore | حالة الإشعار؛ 404 لغير صاحبه؛ 409 لأرشفة تحذير غير مؤكد |
| GET /api/audit | Stakeholder أو SystemAuditor | fromUtc,toUtc,actorId,branchId,entityType,action,pageNumber,pageSize | سجل مرقم، أقصى فترة 366 يومًا |
| GET /api/audit/{id} | المالك/المراقب | معرّف الحدث | تفاصيل قبل/بعد والمنفذ والتتبع |
| GET /api/audit/{id}/reviews | المالك/المراقب | ترقيم | ملاحظات مراجعة محفوظة |
| POST /api/audit/{id}/reviews | المالك/المراقب | {status: Open أو Closed, note: 3–1000 حرف} | إضافة ملاحظة لا تغير الأصل |
| POST /api/audit/export | المالك/المراقب | مرشحات AuditQuery في JSON | ملف JSON حتى 1000 حدث، مع تسجيل التصدير |
| GET /api/audit/delivery-health | المالك/المراقب | — | عدد الانتظار وإعادة المحاولة وأقدم حدث |
| GET /api/finance/branches | المالك/FinanceManager | — | فروع لاختيار التقرير |
| GET /api/finance/stakeholder-profit | المالك/FinanceManager | fromUtc,toUtc,branchId اختياري | التقرير المالي الموجود؛ لم تتغير معادلاته في هذه الحزمة |

التواريخ UTC ونهاية الفترة غير شاملة في API؛ الواجهة تحول يوم النهاية المختار إلى بداية اليوم التالي. الترقيم يبدأ من 1، حجم صفحة التدقيق حتى100. القيم العامة: Severity=Information/Warning، وحالات المراجعة Open/Closed. إجراءات التدقيق: Added/Modified/Deleted وLoginSucceeded/LoginFailed/LoggedOut/Denied وExported.
