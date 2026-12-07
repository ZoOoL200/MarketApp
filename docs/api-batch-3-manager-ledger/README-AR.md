# الدفعة 3: دفتر المدير

القواعد: BR-PRF-03/04/08 وBR-EXP-05/06 وBR-CLS-02/04، وقرارا أحمد في 2026-12-07 عن الإقفال.

## رصيد المدير (BR-PRF-04)
الرصيد = نصيبه من الثلث − السحوبات المعتمدة − عجز الصندوق (والقطع المعيبة المرتجعة تأتي في الدفعة 5).
أنواع القيود: `Settlement` و`Payment` و`Reversal` (موجودة) و`Withdrawal` و`CashShortage` (جديدة).
- قيد السحب أو العجز يفتح حساب المدير حتى قبل أول اعتماد للاستحقاق (`HasSettlement=false`)، وأول اعتماد يحدد تاريخ البداية.
- المدير يرى رصيده وقيوده في أي وقت عبر `GET /api/manager-ledger/{branchId}` (BR-PRF-08).
- صرف المالك المباشر (`payments`) فوق الرصيد يحتاج `AllowAdvance=true`.

## طلبات السحب (BR-EXP-05/06)
| Endpoint | الدور |
|---|---|
| `POST /api/branches/{branchId}/withdrawals` | مدير الفرع نفسه (ويب أو كاشير) |
| `GET /api/branches/{branchId}/withdrawals?Status=` | مدير الفرع نفسه، FinanceManager |
| `POST /api/branches/{branchId}/withdrawals/{id}/cancel` | صاحب الطلب وهو معلّق |
| `GET /api/withdrawals?Status=`، `GET /api/withdrawals/{id}` | FinanceManager |
| `POST /api/withdrawals/{id}/approve` | FinanceManager؛ السلفة تحتاج `AllowAdvance=true` |
| `POST /api/withdrawals/{id}/reject` | FinanceManager مع سبب |

- `PaidFromDrawer=true`: السحب المعتمد يُطرح من النقد المطلوب في الإقفال التالي.
- السحب المعتمد قيد `Withdrawal` في دفتر المدير، والسلفة تجعل رصيده سالبًا وتُعلَّم `IsAdvance`.

## الإقفال
- **العجز:** عند تأكيد المالك يُقيَّد `CashShortage` على المدير الذي أرسل الإقفال (BR-CLS-04).
- **الإرجاع:** `POST /api/daily-closings/{id}/return` مع سبب. تعود العمليات مفتوحة ويعيد المدير العد. لا قبول جزئي.
- **الزيادة:** تبقى أمانة في الدرج (`Branch.HeldCashSdg`)، وتُطرح مثل العهدة في الإقفالات التالية.
  - السجل: `GET /api/branches/{branchId}/held-cash`.
  - الصرف: `POST /api/branches/{branchId}/held-cash/release` (FinanceManager مع سبب).
- الفرق = المعدود − العهدة − الأمانة − النقد المطلوب.

## مؤجل
- القطعة المعيبة المرتجعة على المدير بسعر B: الدفعة 5 (المرتجعات).
- تحويل مصروف مرفوض إلى سحب (BR-EXP-09): الدفعة 4 (المصروفات).
