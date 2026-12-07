# الدفعة 2: طريقة الدفع والإقفال اليومي

القواعد: BR-FIN-07 وBR-CLS-01 إلى BR-CLS-10 من وثيقة BRD.

## طريقة الدفع في البيع (BR-FIN-07)
- `CreateSaleDto.Payment` إلزامي: `Method` = 1 نقدًا، 2 بنكك، 3 مختلط.
- المختلط يرسل `CashAmount` (أكبر من صفر وأقل من الإجمالي)، والباقي بنكك.
- `BankakReference` اختياري، ويُقبل فقط إذا دخل بنكك في الدفع.
- لا يوجد آجل. النقد + بنكك = إجمالي الفاتورة دائمًا (قيد في قاعدة البيانات).
- `SaleDto` يعرض `PaymentMethod` و`CashAmount` و`BankakAmount` و`BankakReference` و`DailyClosingId`.

## طريقة رد المرتجع
- `CreateReturnDto.RefundMethod` إلزامي: 1 نقدًا أو 2 بنكك (لا مختلط).

## العهدة النقدية (BR-CLS-09)
- `PUT /api/branches/{branchId}/cash-float` (FinanceManager)، القيمة 0 إذا لا توجد عهدة.

## مصروف من الدرج (BR-CLS-02)
- `CreateExpenseDto.PaidFromDrawer`. المصروف الذي دخل إقفالًا لا يمكن إلغاؤه.

## الإقفال اليومي
| Endpoint | الدور |
|---|---|
| `GET /api/branches/{branchId}/daily-closings/preview` | مدير الفرع نفسه، FinanceManager |
| `POST /api/branches/{branchId}/daily-closings` | مدير الفرع نفسه فقط |
| `GET /api/branches/{branchId}/daily-closings` | مدير الفرع نفسه، FinanceManager |
| `GET /api/daily-closings?Status=` | FinanceManager |
| `GET /api/daily-closings/{id}` | مدير الفرع نفسه، FinanceManager |
| `POST /api/daily-closings/{id}/confirm` | FinanceManager |

- الإقفال يأخذ كل مبيعات ومرتجعات ومصروفات الدرج التي لم يأخذها إقفال سابق (BR-CLS-10)، وليس يومًا تقويميًا.
- النقد المطلوب = مبيعات نقدية − ردود نقدية − مصروفات الدرج − سحوبات الدرج المعتمدة.
- بنكك المطلوب = مبيعات بنكك − ردود بنكك. المطلوب الكلي = الاثنان معًا.
- الفرق = (النقد المعدود − العهدة) − النقد المطلوب. سالب = عجز، موجب = زيادة.
- تأكيد الإقفال مع زيادة يحتاج ملاحظة المراجعة (BR-CLS-07).

## مؤجل لدفعات لاحقة
- خصم العجز من رصيد المدير: الدفعة 3 (دفتر المدير).
- سحوبات المدير من الدرج: الدفعة 3 (الحقل موجود ويساوي 0 الآن).
- تسجيل المدير لمصروف الدرج بنفسه: الدفعة 4 (المصروفات).
