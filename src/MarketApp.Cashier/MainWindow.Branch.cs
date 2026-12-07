using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.DTOs.Monitoring;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.StockTransfers;

namespace MarketApp.Cashier;

public partial class MainWindow
{
    private bool IsManager => seller?.Roles.Contains("BranchManager") == true;
    private string task = "Stock";
    private bool StockTask => task is "Stock" or "Damage" or "Dispatch" or "Count";
    private record TaskRow(string Title, string Detail, object Data);
    private record SalePart(Guid Invoice, SaleLineDto Line);
    private SubmitBranchRequest? lastRequest;
    private Guid returnId = Guid.NewGuid();

    private void ResetBranch()
    {
        task = "Stock";
        TaskRows.ItemsSource = BranchSite.ItemsSource = CentralSite.ItemsSource = null;
        TaskReason.Clear();
        TaskValue.Clear();
        BranchSearch.Clear();
        lastRequest = null;
        returnId = Guid.NewGuid();
    }

    private async void BranchTask(object sender, RoutedEventArgs e)
    {
        if (!IsManager || busy || sender is not Button { Tag: string next }) return;
        BranchHome.Visibility = Visibility.Collapsed;
        BranchPane.Visibility = Visibility.Visible;
        if (task != next)
        {
            task = next;
            BranchSearch.Clear();
            TaskReason.Clear();
            TaskValue.Clear();
        }
        await RunAsync(LoadBranchTask);
    }

    private async void RefreshBranch(object sender, RoutedEventArgs e) => await RunAsync(LoadBranchTask);

    private int branchSearchVersion;

    private async void BranchSearchChanged(object sender, TextChangedEventArgs e)
    {
        int version = ++branchSearchVersion;
        if (StockTask)
        {
            FilterStock(sender, e);
            return;
        }
        if (task != "Sales" || !BranchPane.IsVisible || !IsManager) return;

        TaskRows.ItemsSource = null;
        TaskSubmit.IsEnabled = false;
        TaskEmpty.Text = "جارٍ البحث…";
        await Task.Delay(280);
        while (version == branchSearchVersion && busy && IsVisible)
            await Task.Delay(50);

        if (version == branchSearchVersion && IsVisible && BranchPane.IsVisible && task == "Sales" && IsManager)
            await RunAsync(LoadBranchTask, keepSearchFocus: true);
    }

    private void FilterStock(object sender, RoutedEventArgs e)
    {
        if (!StockTask || BranchSite?.SelectedItem is not CatalogLocationDto site || TaskRows == null) return;
        var index = sources.FindIndex(x => x.Id == site.Id);
        if (index < 0) return;
        var term = BranchSearch.Text.Trim();
        ShowRows(catalog.Where(p => p.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
            p.Data.Sku.Contains(term, StringComparison.OrdinalIgnoreCase)).Select(p =>
                new TaskRow(p.Name, $"{p.Data.Sku}   ·   الرصيد {p.Balances[index]:0.00}", p)));
    }

    private void ShowRows(IEnumerable<TaskRow> values)
    {
        var list = values.ToList();
        TaskRows.ItemsSource = list;
        TaskEmpty.Text = list.Count == 0 ? "لا توجد نتائج" : "";
    }

    private static Visibility VisibleWhen(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    private async Task LoadBranchTask()
    {
        if (!IsManager || branch == null) return;
        int version = ++branchSearchVersion;
        var action = BranchTools.Children.OfType<Button>().First(x => Equals(x.Tag, task));
        var title = System.Windows.Automation.AutomationProperties.GetName(action);
        BranchTitle.Text = $"{title} · {branch.Name}";
        TaskRows.ItemsSource = null;
        TaskEmpty.Text = "";
        BranchHint.Text = "";
        BalancePanel.Visibility = Visibility.Collapsed;
        AvailableBalance.Text = "";
        TaskSubmit.IsEnabled = false;
        SitePanel.Visibility = VisibleWhen(StockTask);
        DestinationPanel.Visibility = VisibleWhen(task == "Dispatch");
        BranchSearchPanel.Visibility = VisibleWhen(StockTask || task == "Sales");
        BranchSearchLabel.Text = StockTask ? "اسم المنتج أو الرمز" : "رقم الفاتورة";
        TaskActions.Visibility = VisibleWhen(task is not ("Stock" or "Account" or "Requests"));
        ValuePanel.Visibility = VisibleWhen(task is not ("Receive" or "Notices"));
        ReasonPanel.Visibility = VisibleWhen(task != "Notices");
        ReportMismatch.Visibility = VisibleWhen(task == "Receive");
        ReportMismatch.IsEnabled = false;
        TaskSubmit.Content = task switch
        {
            "Receive" => "استلام بالكامل", "Dispatch" => "إنشاء شحنة وإرسالها",
            "Sales" => "إرجاع للمخزون", "Notices" => "تحديد كمقروء", _ => "إرسال للمالية"
        };
        ValueCaption.Text = task switch
        {
            "Expense" => "المبلغ بالجنيه", "Count" => "الكمية الفعلية", _ => "الكمية"
        };
        if (offline && task != "Stock") throw new InvalidOperationException("يلزم الاتصال بالخادم لإدارة الفرع.");
        if (StockTask)
        {
            if (!offline && rows.Count == 0 && !draftChanged && pending == null) await LoadCatalog();
            if (task == "Dispatch")
            {
                var places = await api.GetAsync<List<TransferLocationDto>>("api/transfer-preparation/locations");
                CentralSite.ItemsSource = places.Where(p => p.BranchId == null).ToList();
                CentralSite.SelectedIndex = 0;
            }
            FilterStock(this, new RoutedEventArgs());
            BranchHint.Text = task switch
            {
                "Count" => "اختر الصنف وأدخل الموجود فعليًا، حتى لو كان صفرًا.",
                "Damage" => "اختر الصنف وسجّل الكمية التالفة. يُخصم الرصيد بعد اعتماد المالية.",
                "Dispatch" => "اختر الصنف والمخزن والكمية. يؤكد مسؤول المركزي الاستلام عند وصولها.",
                _ => offline ? "آخر رصيد متاح على هذا الجهاز" : "اختر موقعًا لعرض الرصيد."
            };
        }
        else if (task == "Receive")
        {
            var shipments = await api.PagesAsync<StockTransferDto>("api/stock-transfers");
            var incoming = shipments.Where(t => t.Status == "InTransit" && sources.Any(s => s.Id == t.DestinationLocationId));
            string Item(Guid id) => catalog.FirstOrDefault(p => p.Id == id)?.Name ?? "صنف غير متاح";
            ShowRows(incoming.Select(t => new TaskRow($"{t.SourceLocationName} ← {t.DestinationLocationName} · {t.Number}",
                string.Join("، ", t.Lines.Select(l => $"{Item(l.ProductId)} × {l.Quantity:0.00}")), t)));
            BranchHint.Text = "طابق الكميات قبل الاستلام. عند الاختلاف اكتب السبب واطلب إعادة الشحنة.";
            ReportMismatch.IsEnabled = true;
        }
        else if (task == "Account")
        {
            string path = $"api/manager-ledger/{branch.Id}";
            var account = await api.GetAsync<ManagerAccountDto>(path);
            AvailableBalance.Text = $"{account.AvailableSdg:N2}";
            BalancePanel.Visibility = Visibility.Visible;
            BranchHint.Text = $"المستحق {account.EntitlementSdg:N2} ج.س  ·  المسحوب {account.PaidSdg:N2} ج.س";
            var entries = await api.PagesAsync<ManagerEntryDto>(path + "/entries");
            ShowRows(entries.Select(x => new TaskRow($"{LocalTime(x.CreatedAtUtc):yyyy-MM-dd} · {x.ChangeSdg:N2} ج.س",
                $"{x.Reason} · الرصيد {x.AvailableAfterSdg:N2} ج.س", x)));
        }
        else if (task == "Sales")
        {
            var term = Uri.EscapeDataString(BranchSearch.Text.Trim());
            var page = await api.GetAsync<PagedResult<SaleDto>>($"{SalesPath}/sales?PageSize=100&Search={term}");
            if (version != branchSearchVersion) return;
            BranchHint.Text = $"أحدث {page.Items.Count} من {page.TotalCount} فاتورة · ابحث بالرقم واختر البند السليم لإرجاعه.";
            ShowRows(page.Items.SelectMany(s => s.Lines.Select(l => new TaskRow($"{s.Number} · {l.ProductName}",
                $"{l.SourceLocationName} · بيع {l.Quantity:0.00} · مرتجع {l.ReturnedQuantity:0.00} · {l.Total:N2} ج.س",
                new SalePart(s.Id, l)))));
        }
        else if (task == "Notices")
        {
            var notices = await api.PagesAsync<NotificationDto>("api/notifications?filter=unread");
            ShowRows(notices.Select(n => new TaskRow(n.Title, LocalTime(n.CreatedAtUtc).ToString("yyyy-MM-dd HH:mm"), n)));
        }
        else
        {
            var requests = await api.GetAsync<List<BranchRequestRow>>($"api/branch-requests?branchId={branch.Id}&history=true");
            ShowRows(requests.Where(x => task != "Expense" || x.Kind == "Expense").Select(x =>
                new TaskRow($"{(x.Kind == "Expense" ? "مصروف" : x.Kind == "Count" ? "جرد" : "تالف")} · {x.Product} · {x.Amount ?? x.Quantity:0.00}",
                    $"{x.Reason} · {(x.Status == "Approved" ? "معتمد" : x.Status == "Rejected" ? "مرفوض" : "قيد المراجعة")}", x)));
        }
        TaskSubmit.IsEnabled = true;
        Status.Text = "";
    }

    private async void SubmitTask(object sender, RoutedEventArgs e)
    {
        if (!IsManager || busy || branch == null || !BranchPane.IsVisible) return;
        if (offline) { Status.Text = "يلزم الاتصال بالخادم لإدارة الفرع."; return; }
        var selected = TaskRows.SelectedItem as TaskRow;
        var reason = TaskReason.Text.Trim();
        bool mismatch = sender == ReportMismatch;
        decimal value = 0;
        if (task != "Expense" && selected == null) { Status.Text = "اختر سطرًا أولًا."; return; }
        if (task != "Notices" && (task != "Receive" || mismatch) && reason.Length < 3)
        { Status.Text = "اكتب السبب أولًا."; TaskReason.Focus(); return; }
        if (ValuePanel.IsVisible && (!decimal.TryParse(NormalizeNumber(TaskValue.Text), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value) || value < 0 || value == 0 && task != "Count" ||
            decimal.Round(value, task == "Expense" ? 2 : 3) != value))
        { Status.Text = "راجع القيمة المدخلة."; TaskValue.Focus(); return; }
        string action = mismatch ? "طلب إعادة الشحنة" : TaskSubmit.Content.ToString()!;
        if (task != "Notices" && MessageBox.Show(this, $"{action}؟\n{selected?.Title}\n{(ValuePanel.IsVisible ? value.ToString("N2") : "")} {reason}",
            BranchTitle.Text, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await RunAsync(async () =>
        {
            var product = selected?.Data as ProductChoice;
            var site = BranchSite.SelectedItem as CatalogLocationDto;
            if (task == "Receive" && selected?.Data is StockTransferDto transfer)
            {
                var operation = mismatch ? "request-return" : "receive";
                await api.PostAsync<StockTransferDto>($"api/stock-transfers/{transfer.Id}/{operation}", new { reason });
            }
            else if (task == "Dispatch" && product != null && site != null)
            {
                if (CentralSite.SelectedItem is not TransferLocationDto central) throw new InvalidOperationException("اختر المخزن المركزي.");
                var shipment = await api.PostAsync<StockTransferDto>("api/stock-transfers", new CreateStockTransferDto
                {
                    SourceLocationId = site.Id, DestinationLocationId = central.Id, Notes = reason,
                    Lines = [new() { ProductId = product.Id, Quantity = value }]
                });
                try { await api.PostAsync<StockTransferDto>($"api/stock-transfers/{shipment.Id}/ship", new {}); }
                catch (Exception) { throw new InvalidOperationException($"راجع حالة الشحنة {shipment.Number} في التحويلات قبل إعادة المحاولة."); }
            }
            else if (task == "Sales" && selected?.Data is SalePart part)
            {
                if (value > part.Line.Quantity - part.Line.ReturnedQuantity) throw new InvalidOperationException("الكمية أكبر من المتبقي.");
                await api.PostAsync<ReturnDto>($"{SalesPath}/sales/{part.Invoice}/returns", new CreateReturnDto
                {
                    ClientReturnId = returnId, Reason = reason,
                    // Legacy screen refunds from the drawer; the new cashier design lets the manager pick Bankak.
                    RefundMethod = MarketApp.Domain.Enums.PaymentMethod.Cash,
                    Lines = [new() { SalesInvoiceLineId = part.Line.Id, Quantity = value, Restock = true }]
                });
                returnId = Guid.NewGuid();
            }
            else if (task == "Notices" && selected?.Data is NotificationDto notice)
                await api.PostAsync<NotificationDto>($"api/notifications/{notice.Id}/read", new {});
            else if (task is "Expense" or "Damage" or "Count")
            {
                bool expense = task == "Expense";
                var request = new SubmitBranchRequest(lastRequest?.Id ?? Guid.NewGuid(), task, branch.Id,
                    expense ? null : site?.Id, expense ? null : product?.Id, value, reason,
                    task == "Count" && site != null ? product?.Balances[sources.IndexOf(site)] : null);
                if (request != lastRequest) lastRequest = request with { Id = Guid.NewGuid() };
                await api.PostAsync<object>("api/branch-requests", lastRequest!);
                lastRequest = null;
            }
            else return;
            TaskReason.Clear();
            TaskValue.Clear();
            TaskRows.SelectedItem = null;
            try
            {
                if ((task is "Receive" or "Sales") && rows.Count == 0 && !draftChanged && pending == null) await LoadCatalog();
                await LoadBranchTask();
                Status.Text = "تم تنفيذ الإجراء.";
            }
            catch (Exception) { Status.Text = "تم تنفيذ الإجراء. تعذّر تحديث العرض، اضغط تحديث."; }
        });
    }
}
