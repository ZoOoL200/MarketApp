using MarketApp.Application.Services;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using MarketApp.Application.DTOs.Sales;
using Microsoft.Win32;

namespace MarketApp.Cashier;

public partial class MainWindow
{
    private List<RegisterSaleDto> postedRegisterSales = [];
    private List<QueuedSale> outbox = [];
    private readonly Dictionary<Guid, string> syncIssues = [];
    private CashReceipt? lastReceipt;
    private bool offline;
    private bool showQueue;
    private DateOnly? historyDay;
    private bool settingRegisterPicker;

    private void SetRegisterPicker(DateOnly? day)
    {
        settingRegisterPicker = true;
        try
        {
            var today = SaleReceiptNumber.BusinessDay(DateTime.UtcNow);
            RegisterDate.DisplayDateEnd = today.ToDateTime(TimeOnly.MinValue);
            RegisterDate.SelectedDate = (day ?? today).ToDateTime(TimeOnly.MinValue);
        }
        finally { settingRegisterPicker = false; }
    }

    private async Task LoadRegisterAsync(DateOnly? selected)
    {
        var today = SaleReceiptNumber.BusinessDay(DateTime.UtcNow);
        var day = selected ?? today;
        var iso = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var fetched = await api.PagesAsync<RegisterSaleDto>($"{SalesPath}/sales/register-today?day={iso}");
        postedRegisterSales = fetched;
        historyDay = day == today ? null : day;
        SetRegisterPicker(historyDay);
        DisplayRegister();
    }

    private async void RegisterDateChanged(object sender, SelectionChangedEventArgs e)
    {
        if (settingRegisterPicker || busy || !SalePanel.IsVisible) return;
        DateOnly? selected = RegisterDate.SelectedDate is DateTime value ? DateOnly.FromDateTime(value) : null;
        await ChangeRegisterDay(selected);
    }

    private async void TodayClick(object sender, RoutedEventArgs e) => await ChangeRegisterDay(null);

    private Task ChangeRegisterDay(DateOnly? day) => RunAsync(async () =>
    {
        try
        {
            if (offline) throw new InvalidOperationException("اتصل بالخادم لعرض مبيعات يوم آخر.");
            await LoadRegisterAsync(day);
            Status.Text = "";
        }
        catch
        {
            RegisterSummary.Text = "تعذّر تحديث السجل. أعد اختيار اليوم للمحاولة.";
            TodaySales.ItemsSource = null;
            EmptyRegister.Visibility = Visibility.Collapsed;
            throw;
        }
        finally { SetRegisterPicker(historyDay); }
    });

    public sealed record RegisterRow(string Number, string Time, decimal Total, string Channel, Guid? LocalId);

    private IEnumerable<QueuedSale> MyQueue => outbox.Where(q => q.SellerId == seller!.Id && q.BranchId == branch!.Id);
    private static readonly TimeZoneInfo Sudan = SaleReceiptNumber.BranchZone;
    private static DateTime LocalTime(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, Sudan);

    private int receiptSearchVersion;

    private async void ReceiptSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (seller == null || branch == null || !HistoryPane.IsVisible) return;
        DisplayRegister();
        var version = receiptSearchVersion;
        var number = ReceiptSearch.Text.Trim();
        if (number.Length == 0 || showQueue || offline || TodaySales.Items.Count > 0) return;

        // A complete invoice or offline reference can also identify a sale outside this day.
        await Task.Delay(280);
        while (busy && version == receiptSearchVersion && HistoryPane.IsVisible)
            await Task.Delay(50);
        if (!HistoryPane.IsVisible || version != receiptSearchVersion || offline) return;
        await RunAsync(async () =>
        {
            try
            {
                var path = $"{SalesPath}/sales/register-receipt?number={Uri.EscapeDataString(number)}";
                var sale = await api.GetAsync<SaleDto>(path);
                if (version != receiptSearchVersion) return;
                var time = LocalTime(sale.SoldAtUtc);
                RegisterHeading.Text = $"نتيجة البحث · {time:yyyy-MM-dd}";
                RegisterSummary.Text = $"فاتورة واحدة · {sale.Total:N2} ج.س";
                TodaySales.ItemsSource = new[] { new RegisterRow(sale.Number, time.ToString("HH:mm"),
                    sale.Total, sale.IsOffline ? "تمت المزامنة" : "متصل", null) };
                EmptyRegister.Visibility = Visibility.Collapsed;
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                if (version == receiptSearchVersion) EmptyRegister.Text = "لا توجد فاتورة مطابقة.";
            }
            Status.Text = "";
        }, keepSearchFocus: true);
    }

    private void DisplayRegister()
    {
        receiptSearchVersion++;
        var day = historyDay?.ToDateTime(TimeOnly.MinValue) ?? LocalTime(DateTime.UtcNow).Date;
        var local = MyQueue.Where(q => showQueue || LocalTime(q.Submission.SoldAtUtc).Date == day)
            .Select(q => (q.Submission.SoldAtUtc, Row: new RegisterRow(q.Receipt.Number,
                LocalTime(q.Submission.SoldAtUtc).ToString(showQueue ? "MM-dd HH:mm" : "HH:mm"), q.Receipt.Total,
                syncIssues.ContainsKey(q.Id) ? "تحتاج إلى مراجعة" : "بانتظار المزامنة", q.Id)));
        var posted = postedRegisterSales.Where(s => !showQueue && LocalTime(s.SoldAtUtc).Date == day)
            .Select(s => (s.SoldAtUtc, Row: new RegisterRow(s.Number, LocalTime(s.SoldAtUtc).ToString("HH:mm"),
                s.Total, s.IsOffline ? "تمت المزامنة" : "متصل", null)));
        var registerRows = local.Concat(posted).OrderByDescending(x => x.SoldAtUtc).Select(x => x.Row).ToList();
        var term = ReceiptSearch.Text.Trim();
        if (term.Length > 0)
            registerRows = registerRows.Where(r => r.Number.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        TodaySales.ItemsSource = registerRows;
        var postedRows = registerRows.Where(row => row.LocalId == null).ToList();
        int waiting = registerRows.Count - postedRows.Count;
        RegisterSummary.Text = showQueue
            ? $"{waiting} فاتورة محلية  ·  {registerRows.Sum(row => row.Total):N2} ج.س"
            : $"الفواتير المسجلة: {postedRows.Count}  ·  الإجمالي قبل المرتجعات: {postedRows.Sum(row => row.Total):N2} ج.س";
        if (!showQueue && waiting > 0) RegisterSummary.Text += $"  ·  معلّقة خارج الإجمالي: {waiting}";
        if (!showQueue && offline) RegisterSummary.Text += "  ·  المتاح على الجهاز فقط";
        EmptyRegister.Visibility = registerRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyRegister.Text = term.Length > 0 ? "لا توجد نتائج مطابقة في هذا السجل." : showQueue ? "لا توجد فواتير معلّقة." : "لا توجد مبيعات مسجلة لهذا اليوم.";
        if (term.Length > 0) RegisterSummary.Text = "نتائج البحث · " + RegisterSummary.Text;
        RegisterDayTools.Visibility = showQueue ? Visibility.Collapsed : Visibility.Visible;
        RegisterHeading.Text = showQueue ? "فواتيري بانتظار المزامنة" : historyDay == null ? "مبيعاتي اليوم" : $"مبيعاتي · {day:yyyy-MM-dd}";
        QueueNav.Content = $"المزامنة ({MyQueue.Count()})";
        SyncQueue.Visibility = showQueue ? Visibility.Visible : Visibility.Collapsed;
        ExportQueue.Visibility = showQueue ? Visibility.Visible : Visibility.Collapsed;
        SyncQueue.IsEnabled = MyQueue.Any() && pending == null;
        PrintLast.IsEnabled = lastReceipt != null;
        UpdateMode();
    }

    private void UpdateMode()
    {
        ModeButton.IsEnabled = pending == null;
        Confirm.Content = pending != null ? "التحقق بإعادة إرسال نفس الفاتورة" :
            offline ? "حفظ البيع محليًا  ·  F9" : "إتمام البيع  ·  F9";
        ModeButton.Content = offline ? "استعادة الاتصال" : "البيع دون اتصال";
        ShowConnection();
        RegisterDayTools.IsEnabled = !offline;
    }

    private async void ModeClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (pending != null) return;
        if (offline)
        {
            await LoadCatalog();
            await RefreshRegisterAsync();
            manualOffline = offline = false;
        }
        else manualOffline = offline = true;
        UpdateMode();
        Status.Text = offline ? "سيُحفظ البيع على هذا الجهاز حتى المزامنة." : "البيع المتصل نشط.";
    });

    private void RememberPosted(SaleDto sale)
    {
        postedRegisterSales.RemoveAll(r => r.Number == sale.Number);
        postedRegisterSales.Add(new(sale.Number, sale.SoldAtUtc, sale.Total, sale.IsOffline));
    }

    private void SetLastReceipt(CashReceipt receipt)
    {
        lastReceipt = receipt;
        PrintLast.IsEnabled = true;
    }

    private void PrintReceipt(CashReceipt receipt)
    {
        try { Status.Text = receipt.Print() ? "أُرسل الإيصال للطباعة." : "أُلغيت الطباعة."; }
        catch (Exception ex) { Status.Text = $"تعذرت الطباعة. يمكنك إعادة طباعة الإيصال. {ex.Message}"; }
    }

    private void PrintLastClick(object sender, RoutedEventArgs e)
    {
        if (lastReceipt != null) PrintReceipt(lastReceipt);
    }

    private async void PrintRegisterClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: RegisterRow row }) return;
        await RunAsync(async () =>
        {
            if (row.LocalId is Guid id)
            {
                PrintReceipt(MyQueue.Single(q => q.Id == id).Receipt);
                return;
            }
            var sale = await api.GetAsync<SaleDto>($"{SalesPath}/sales/register-receipt?number={Uri.EscapeDataString(row.Number)}");
            PrintReceipt(CashReceipt.Posted(sale, branch!.Name, seller!.FullName));
        });
    }

    private async void FindReceiptClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        receiptSearchVersion++;
        string number = ReceiptSearch.Text.Trim();
        if (number.Length == 0) { Status.Text = "أدخل الرقم المطبوع على الإيصال."; return; }
        var matches = MyQueue.Where(q => q.Receipt.Number == number).Take(2).ToList();
        if (matches.Count > 1) { Status.Text = "اختر الإيصال حسب وقت البيع من قائمة الفواتير المعلّقة."; return; }
        if (matches.Count == 1) { PrintReceipt(matches[0].Receipt); return; }
        if (offline) { Status.Text = "اتصل بالخادم للبحث في الإيصالات المرحلة."; return; }
        try
        {
            var sale = await api.GetAsync<SaleDto>($"{SalesPath}/sales/register-receipt?number={Uri.EscapeDataString(number)}");
            PrintReceipt(CashReceipt.Posted(sale, branch!.Name, seller!.FullName));
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        { Status.Text = "لم يُعثر على الإيصال ضمن مبيعاتك في هذا الفرع."; }
    });

    private void QueueOffline(CreateSaleDto sale)
    {
        if (Remaining <= TimeSpan.Zero) throw new InvalidOperationException("انتهت مهلة البيع. اتصل بالخادم وحدّث الأسعار.");
        var now = DateTime.UtcNow;
        string number = SaleReceiptNumber.OfflineReference(sale.ClientSaleId, SaleReceiptNumber.BusinessDay(now));
        if (!rows.All(LineIsCurrent))
            throw new InvalidOperationException("راجع الرصيد والسعر وتوزيع الصرف قبل الحفظ المحلي.");
        sale.Notes = SaleReceiptNumber.OfflineNotePrefix + number;
        var lines = rows.Select(r => new ReceiptLine(r.Name, catalog.Single(p => p.Id == r.Id).Data.Sku,
            r.Units, r.UnitPrice, r.Subtotal)).ToList();
        var receipt = new CashReceipt(number, branch!.Name, seller!.FullName, now, lines.Sum(l => l.Total), lines, true);
        var queued = new QueuedSale(branch.Id, seller.Id, new SyncSaleDto { SoldAtUtc = now, Sale = sale }, receipt);
        api.Server.Outbox.Save(queued);
        outbox.Add(queued);
        ApplyLocalDebit(sale);
        rows.Clear();
        PayCash.IsChecked = false;
        Products.SelectedItem = null;
        Search.Clear();
        ProductQuery.Clear();
        SetLastReceipt(receipt);
        LoadEditor();
        DisplayRegister();
        Status.Text = $"حُفظ الإيصال {number} على الجهاز. يمكنك طباعته الآن.";
    }

    private void ApplyLocalDebit(CreateSaleDto sale)
    {
        foreach (var line in sale.Lines)
        {
            var product = catalog.FirstOrDefault(p => p.Id == line.ProductId);
            int i = sources.FindIndex(s => s.Id == (line.SourceLocationId ?? sale.InventoryLocationId));
            if (product != null && i >= 0) product.Debit(i, line.Quantity);
        }
    }

    private async void SyncClick(object sender, RoutedEventArgs e) => await RunAsync(SyncRegister);

    private async Task SyncRegister()
    {
        int posted = 0;
        try
        {
            foreach (var entry in MyQueue.ToList())
            {
                SaleDto sale;
                try { sale = await api.PostAsync<SaleDto>($"{SalesPath}/sales/sync", entry.Submission); }
                catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict)
                {
                    syncIssues[entry.Id] = ex.Message;
                    continue;
                }
                if (sale.ClientSaleId != entry.Id || sale.BranchId != entry.BranchId || sale.SoldByUserId != entry.SellerId)
                    throw new InvalidDataException("تعذر مطابقة رد المزامنة مع الفاتورة المحلية.");
                api.Server.Outbox.Acknowledge(entry);
                outbox.Remove(entry);
                syncIssues.Remove(entry.Id);
                var receipt = CashReceipt.Posted(sale, branch!.Name, seller!.FullName);
                if (lastReceipt?.Number == entry.Receipt.Number) SetLastReceipt(receipt);
                RememberPosted(sale);
                posted++;
            }
            await LoadCatalog();
            await RefreshRegisterAsync();
            Status.Text = MyQueue.Any() ? $"اعتمد الخادم {posted} فاتورة. افتح المعلّقة للاطلاع على سبب التعذر."
                : $"اكتملت المزامنة · {posted} فاتورة.";
            if (!MyQueue.Any()) manualOffline = offline = false;
        }
        finally { DisplayRegister(); }
    }

    private void RegisterSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TodaySales.SelectedItem is RegisterRow { LocalId: Guid id } && syncIssues.TryGetValue(id, out var issue))
            Status.Text = issue;
    }

    private void ExportClick(object sender, RoutedEventArgs e)
    {
        if (TodaySales.SelectedItem is not RegisterRow { LocalId: Guid id })
        { Status.Text = "اختر فاتورة محلية لتصدير طلب مراجعتها."; return; }
        var entry = MyQueue.Single(q => q.Id == id);
        var dialog = new SaveFileDialog { FileName = entry.Receipt.Number + ".json", Filter = "JSON (*.json)|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var file = new RegisterReviewFile(entry.BranchId, entry.Receipt.Number, entry.Receipt.Seller,
                new ReconcileSaleDto { OriginalSellerUserId = entry.SellerId, Submission = entry.Submission });
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true }));
            Status.Text = $"تم تصدير طلب مراجعة للفرع {branch!.Name}.";
        }
        catch (Exception ex) { Status.Text = $"تعذر تصدير طلب المراجعة. {ex.Message}"; }
    }
}
