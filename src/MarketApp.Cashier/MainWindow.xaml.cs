using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MarketApp.Application.DTOs.Branches;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.Users;

namespace MarketApp.Cashier;

public partial class MainWindow : Window
{
    private RegisterApi api;
    private bool serverReady;
    private readonly ObservableCollection<CartRow> rows = [];
    private List<ProductChoice> catalog = [];
    private List<CatalogLocationDto> sources = [];
    private UserDetailsDto? seller;
    private BranchDto? branch;
    private CatalogLocationDto? location;
    private CreateSaleDto? pending;
    private bool busy;
    private bool focusScannerAfterRun;
    private bool draftChanged;
    private bool selectingBranch;
    private const int PageSize = 24;
    private int pageIndex;
    private List<ProductChoice> filtered = [];
    private List<ProductChoice> visibleProducts = [];
    private CancellationTokenSource? photoLoad;
    private bool dark;

    public MainWindow() : this(null) { }

    internal MainWindow(RegisterApi? registerApi)
    {
        dark = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1) is int light && light == 0;
        ApplyTheme();
        InitializeComponent();
        try
        {
            api = registerApi ?? new RegisterApi(RegisterServer.Load());
            serverReady = true;
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            api = new RegisterApi(RegisterServer.Local);
            Status.Text = "تعذرت قراءة إعداد الخادم. اختر الخادم واحفظ عنوانه للدخول.";
        }
        ServerAddress.Text = serverReady ? api.Server.Address.AbsoluteUri : "اختر الخادم";
        Basket.ItemsSource = rows;
        Loaded += (_, _) => Username.Focus();
        Closed += (_, _) => { photoLoad?.Cancel(); api.Dispose(); };
    }

    private void ServerClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ServerWindow(serverReady ? api.Server.Address.AbsoluteUri : "") { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Selection is not RegisterServer selected) return;
        photoLoad?.Cancel();
        api.Dispose();
        api = new RegisterApi(selected);
        seller = null;
        Password.Clear();
        serverReady = true;
        ServerAddress.Text = selected.Address.AbsoluteUri;
        Status.Text = "حُفظ عنوان الخادم.";
        Username.Focus();
    }

    private void ThemeClick(object sender, RoutedEventArgs e)
    {
        dark = !dark;
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        var app = System.Windows.Application.Current;
#pragma warning disable WPF0001 // WPF marks programmatic Fluent theme selection as experimental.
        app.ThemeMode = dark ? System.Windows.ThemeMode.Dark : System.Windows.ThemeMode.Light;
#pragma warning restore WPF0001
        void Brush(string key, string light, string night)
        {
            var color = (Color)ColorConverter.ConvertFromString(dark ? night : light);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            app.Resources[key] = brush;
        }
        Brush("CanvasBrush", "#F7F7F8", "#101A23");
        Brush("CardBrush", "#FFFFFF", "#192831");
        Brush("TintBrush", "#EDF1FC", "#23324F");
        Brush("LineBrush", "#CFDCE0", "#3F555F");
        Brush("InkBrush", "#162138", "#EFF8F4");
        Brush("MutedBrush", "#495973", "#B5CDC6");
        Brush("FocusBrush", "#002FA7", "#A9BFFF");
        Brush("AccentBrush", "#002FA7", "#264DB8");
        Brush("ErrorBrush", "#A32631", "#FFB8BE");
    }

    private void WindowKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F2 && CheckoutPane.IsVisible && CatalogPanel.IsEnabled)
        {
            Search.Focus();
            Search.SelectAll();
            e.Handled = true;
        }
    }

    private void FocusScanner()
    {
        if (busy) { focusScannerAfterRun = true; return; }
        if (!CheckoutPane.IsVisible || pending != null) return;
        Search.Focus();
        Search.SelectAll();
    }

    private void EditorKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || pending != null) return;
        e.Handled = true;
        AddClick(sender, e);
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (busy) return;
        busy = true;
        Forms.IsEnabled = Logout.IsEnabled = false;
        Status.Text = "جارٍ الاتصال…";
        try { await action(); }
        catch (HttpRequestException e) when (e.StatusCode == null)
        { Status.Text = "تعذر الاتصال بخادم المبيعات. تحقق من عنوان الخادم والاتصال به."; }
        catch (TaskCanceledException) { Status.Text = "انتهت مهلة الاتصال. تحقق من الشبكة وأعد المحاولة."; }
        catch (Exception e) { Status.Text = e.Message; }
        finally
        {
            busy = false;
            Forms.IsEnabled = Logout.IsEnabled = true;
            if (focusScannerAfterRun)
            {
                focusScannerAfterRun = false;
                FocusScanner();
            }
            if (pending != null) Status.Text += " • توجد فاتورة بانتظار تأكيد النتيجة.";
        }
    }

    private async void LoginClick(object sender, RoutedEventArgs e) => await SignIn();
    private async void PasswordKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; await SignIn(); }
    }

    private Task SignIn() => RunAsync(async () =>
    {
        if (!serverReady) throw new InvalidOperationException("افتح إعداد الخادم واحفظ العنوان أولًا.");
        api.Clear();
        await api.LoginAsync(Username.Text.Trim(), Password.Password);
        Password.Clear();
        seller = await api.GetAsync<UserDetailsDto>("api/auth/profile");
        if (!seller.Roles.Contains("Seller"))
        {
            await api.LogoutAsync();
            throw new InvalidOperationException("تحتاج إلى حساب بائع لفتح الكاشير.");
        }
        var available = await api.PagesAsync<BranchDto>("api/branches?IsActive=true");
        selectingBranch = true;
        try
        {
            Branches.ItemsSource = available.Where(b => seller.BranchIds.Contains(b.Id)).ToList();
            Branches.SelectedIndex = Branches.Items.Count > 0 ? 0 : -1;
        }
        finally { selectingBranch = false; }
        LoginPanel.Visibility = Visibility.Collapsed;
        Logout.Visibility = ScopePanel.Visibility = Visibility.Visible;
        Operator.Text = seller.FullName;
        await LoadLocations();
    });

    private async void BranchChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!selectingBranch && !busy) await RunAsync(LoadLocations);
    }

    private async Task LoadLocations()
    {
        Locations.ItemsSource = null;
        if (Branches.SelectedItem is not BranchDto selected)
        { Status.Text = "لم يُعيّن لهذا البائع فرع نشط."; return; }
        var list = await api.PagesAsync<CatalogLocationDto>($"api/branches/{selected.Id}/catalog/locations");
        Locations.ItemsSource = list;
        Locations.SelectedIndex = list.Count > 0 ? 0 : -1;
        Status.Text = list.Count == 0 ? "لا يوجد موقع بيع نشط في هذا الفرع." : "اختر الموقع الذي يبدأ منه توزيع الصرف.";
    }

    private string SalesPath => $"api/branches/{branch!.Id}";
    private string PendingPath => Path.Combine(api.Server.SalesDirectory,
        $"{seller!.Id}-{branch!.Id}-{location!.Id}.json");

    private async void OpenClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        branch = Branches.SelectedItem as BranchDto;
        location = Locations.SelectedItem as CatalogLocationDto;
        if (branch == null || location == null) throw new InvalidOperationException("اختر فرعًا وموقعًا.");
        pending = File.Exists(PendingPath)
            ? JsonSerializer.Deserialize<CreateSaleDto>(await File.ReadAllTextAsync(PendingPath))
                ?? throw new InvalidDataException("تعذرت قراءة الفاتورة المعلقة.")
            : null;
        sources = Locations.Items.Cast<CatalogLocationDto>().OrderByDescending(l => l.Id == location.Id).ToList();
        outbox = api.Server.Outbox.Read(branch.Id);
        await LoadCatalog();
        rows.Clear();
        if (pending != null)
            foreach (var group in pending.Lines.GroupBy(l => l.ProductId))
            {
                var first = group.First();
                var product = catalog.FirstOrDefault(p => p.Id == group.Key);
                var parts = group.Select(l =>
                {
                    var id = l.SourceLocationId ?? pending.InventoryLocationId;
                    var name = sources.FirstOrDefault(x => x.Id == id)?.Name ?? "الموقع المحفوظ";
                    return new Portion(id, name, checked((int)l.Quantity));
                }).ToList();
                rows.Add(new(group.Key, product?.Name ?? "صنف من الفاتورة المعلقة",
                    first.SellingUnitPrice, first.PriceRevision, parts));
            }
        Operator.Text = $"{seller!.FullName}   ·   {branch.Name}   ·   {location.Name}";
        ReturnsNav.Visibility = CanReadReturns ? Visibility.Visible : Visibility.Collapsed;
        SelectWorkspace(SaleNav);
        ScopePanel.Visibility = Visibility.Collapsed;
        SalePanel.Visibility = Visibility.Visible;
        UpdateBasket();
        FocusScanner();
    });

    private async Task LoadCatalog()
    {
        var stock = await api.PagesAsync<CatalogStockDto>($"{SalesPath}/catalog/stock");
        var balances = stock.ToDictionary(x => (x.ProductId, x.InventoryLocationId), x => x.Quantity);
        foreach (var entry in outbox)
            foreach (var line in entry.Submission.Sale.Lines)
            {
                var key = (line.ProductId, line.SourceLocationId ?? entry.Submission.Sale.InventoryLocationId);
                balances[key] = Math.Max(0, balances.GetValueOrDefault(key) - line.Quantity);
            }
        var products = await api.PagesAsync<CatalogProductDto>($"{SalesPath}/catalog");
        catalog = products.Select(p => new ProductChoice(p,
            sources.Select(l => balances.GetValueOrDefault((p.Id, l.Id))).ToArray(), sources)).ToList();
        FilterProducts();
        Status.Text = "تم تحديث الأصناف وأرصدة مواقع الفرع.";
    }

    private Task RefreshRegisterAsync() => LoadRegisterAsync(historyDay);

    private async void RefreshClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        await LoadCatalog();
        await RefreshRegisterAsync();
    });

    private void SearchChanged(object sender, TextChangedEventArgs e) => FilterProducts();
    private void FilterProducts()
    {
        if (Products == null) return;
        string term = Search.Text.Trim();
        filtered = catalog.Where(p => p.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)
            || p.Data.Sku.Contains(term, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => term.Length > 0 && p.Data.Sku.Equals(term, StringComparison.OrdinalIgnoreCase)).ToList();
        pageIndex = 0;
        ShowPage();
    }

    private void PrevClick(object sender, RoutedEventArgs e) { if (pageIndex > 0) { pageIndex--; ShowPage(); } }
    private void NextClick(object sender, RoutedEventArgs e)
    {
        if ((pageIndex + 1) * PageSize < filtered.Count) { pageIndex++; ShowPage(); }
    }

    private void ShowPage()
    {
        photoLoad?.Cancel();
        var page = filtered.Skip(pageIndex * PageSize).Take(PageSize).ToList();
        foreach (var product in visibleProducts.Except(page)) product.Photo = null;
        visibleProducts = page;
        Products.ItemsSource = page;
        if (page.Count > 0) Products.ScrollIntoView(page[0]);
        PageNote.Text = filtered.Count == 0 ? "لا توجد أصناف مطابقة" :
            $"{filtered.Count} صنف · الصفحة {pageIndex + 1} من {(filtered.Count + PageSize - 1) / PageSize}";
        Prev.IsEnabled = pageIndex > 0;
        Next.IsEnabled = (pageIndex + 1) * PageSize < filtered.Count;
        if (page.Count > 0) _ = LoadPagePhotosAsync(page);
    }

    private async Task LoadPagePhotosAsync(List<ProductChoice> page)
    {
        using var load = new CancellationTokenSource();
        photoLoad = load;
        try
        {
            await Task.Delay(180, load.Token);
            foreach (var p in page)
            {
                load.Token.ThrowIfCancellationRequested();
                var photo = p.Data.Photos.FirstOrDefault();
                if (photo is null || p.Photo is not null) continue;
                try
                {
                    var image = await api.ThumbnailAsync(p.Id, photo.Id, load.Token);
                    load.Token.ThrowIfCancellationRequested();
                    p.Photo = image;
                }
                catch (Exception) when (!load.IsCancellationRequested)
                {
                    // A missing or unreadable catalog photo leaves the product and its stock available.
                }
            }
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested) { }
        finally { if (photoLoad == load) photoLoad = null; }
    }

    private void PrintLabelClick(object sender, RoutedEventArgs e)
    {
        if (Products.SelectedItem is not ProductChoice product) return;
        try
        {
            if (SkuLabel.Print(product.Data.Sku))
                Status.Text = $"أُرسل ملصق {product.Data.Sku} إلى الطابعة.";
        }
        catch (Exception ex) { Status.Text = $"تعذرت طباعة الملصق. {ex.Message}"; }
    }
    private void DraftChanged(object sender, TextChangedEventArgs e)
    {
        if (Products?.SelectedItem == null || UndoEdit == null) return;
        EditorError.Visibility = Visibility.Collapsed;
        draftChanged = true;
        UpdateBasket();
    }
    private void UndoClick(object sender, RoutedEventArgs e) { LoadEditor(); FocusScanner(); }
    private void ProductChanged(object sender, SelectionChangedEventArgs e) => LoadEditor();
    private void LoadEditor()
    {
        if (UndoEdit == null || Total == null || EmptyBasket == null || Confirm == null) return;
        EditorError.Visibility = Visibility.Collapsed;
        PrintLabel.IsEnabled = Products.SelectedItem is ProductChoice;
        if (Products.SelectedItem is not ProductChoice p)
        { PriceHint.Text = ""; Price.Clear(); draftChanged = false; UpdateBasket(); return; }
        var row = rows.FirstOrDefault(x => x.Id == p.Id);
        Quantity.Text = (row?.Units ?? 1).ToString();
        Price.Text = (row?.UnitPrice ?? DefaultPrice(p))?.ToString("0.00") ?? "";
        PriceHint.Text = p.Data.MinimumSellingPrice is decimal min
            ? $"المتاح {decimal.Floor(p.Available):0} قطعة  ·  الحد الأدنى {CashFloor(min):N2} ج.س"
            : "لم يُحدد حد أدنى للبيع.";
        draftChanged = false;
        UpdateBasket();
    }

    // Round upwards to the nearest payable cent so a four-place floor is never undercut.
    private static decimal CashFloor(decimal price) => decimal.Ceiling(price * 100m) / 100m;
    private static decimal? DefaultPrice(ProductChoice p) => p.Data.MinimumSellingPrice is decimal min
        ? Math.Max(CashFloor(min), Math.Round(p.Data.SuggestedSellingPrice ?? min, 2, MidpointRounding.AwayFromZero)) : null;

    private void SearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || pending != null) return;
        e.Handled = true;
        var match = catalog.FirstOrDefault(p => p.Data.Sku.Equals(Search.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        if (match == null) { Status.Text = "اختر الصنف من النتائج أو امسح رمز SKU كاملًا."; return; }
        var existing = rows.FirstOrDefault(x => x.Id == match.Id);
        Products.SelectedItem = match;
        if (StoreLine(match, (existing?.Units ?? 0) + 1, existing?.UnitPrice ?? DefaultPrice(match)))
        { FocusScanner(); }
    }
    internal static string NormalizeNumber(string input)
    {
        var digits = input.Trim().Select(c => c switch
        {
            >= '٠' and <= '٩' => (char)('0' + c - '٠'),
            >= '۰' and <= '۹' => (char)('0' + c - '۰'),
            '٫' => '.',
            _ => c
        });
        return new string(digits.ToArray()).Replace(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, ".");
    }

    private void ShowEditorError(TextBox field, string message)
    {
        EditorError.Text = Status.Text = message;
        EditorError.Visibility = Visibility.Visible;
        field.Focus();
        field.SelectAll();
    }

    private void AddClick(object sender, RoutedEventArgs e)
    {
        if (Products.SelectedItem is not ProductChoice p) { Status.Text = "اختر صنفًا أولًا."; Search.Focus(); return; }
        if (!int.TryParse(NormalizeNumber(Quantity.Text), NumberStyles.None, CultureInfo.InvariantCulture, out var units)) { ShowEditorError(Quantity, "أدخل كمية صحيحة."); return; }
        if (!decimal.TryParse(NormalizeNumber(Price.Text), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var price))
        { ShowEditorError(Price, "أدخل سعرًا صالحًا."); return; }
        if (StoreLine(p, units, price)) FocusScanner();
    }
    private bool StoreLine(ProductChoice p, int units, decimal? price)
    {
        if (pending != null) return false;
        if (units < 1 || units > 1000000 || units > p.Balances.Sum(decimal.Floor))
        { ShowEditorError(Quantity, "الكمية المطلوبة تتجاوز الرصيد أو خارج النطاق."); return false; }
        if (p.Data.MinimumSellingPrice is not decimal min || price is not decimal amount
            || amount < min || amount > 1000000000m || decimal.Round(amount, 2) != amount)
        { ShowEditorError(Price, "تحقق من الحد الأدنى وأدخل سعرًا بمنزلتين عشريتين كحد أقصى."); return false; }
        var row = rows.FirstOrDefault(x => x.Id == p.Id);
        var parts = Allocate(p, units, row?.Parts ?? []);
        if (!FitsInvoice(row, parts.Count)) return false;
        CartRow updated = new(p.Id, p.Name, amount, p.Data.PriceRevision, parts);
        if (row == null) rows.Add(updated); else rows[rows.IndexOf(row)] = updated;
        EditorError.Visibility = Visibility.Collapsed;
        Quantity.Text = units.ToString();
        draftChanged = false;
        Basket.SelectedItem = updated;
        Basket.ScrollIntoView(updated);
        UpdateBasket();
        Status.Text = $"تم تحديث {p.Name} في الفاتورة.";
        return true;
    }

    private List<Portion> Allocate(ProductChoice product, int units, IReadOnlyList<Portion> existing)
    {
        var result = new int[sources.Count];
        int remaining = units;
        // Retain the seller's choices, then take any extra units from the preferred source first.
        for (int i = 0; i < sources.Count; i++)
        {
            int previous = existing.FirstOrDefault(p => p.LocationId == sources[i].Id)?.Units ?? 0;
            result[i] = (int)Math.Min(Math.Min(previous, remaining), decimal.Floor(product.Balances[i]));
            remaining -= result[i];
        }
        for (int i = 0; remaining > 0 && i < sources.Count; i++)
        {
            int extra = (int)Math.Min(remaining, decimal.Floor(product.Balances[i]) - result[i]);
            result[i] += extra;
            remaining -= extra;
        }
        return sources.Select((l, i) => new Portion(l.Id, l.Name, result[i])).Where(p => p.Units > 0).ToList();
    }

    private bool FitsInvoice(CartRow? current, int newCount)
    {
        if (rows.Where(r => r != current).Sum(r => r.Parts.Count) + newCount <= 100) return true;
        Status.Text = "الحد الأقصى 100 سطر صرف في الفاتورة.";
        return false;
    }

    private void SplitClick(object sender, RoutedEventArgs e)
    {
        if (Basket.SelectedItem is not CartRow row || pending != null)
        { Status.Text = "اختر الصنف من الفاتورة."; return; }
        var product = catalog.FirstOrDefault(p => p.Id == row.Id);
        if (product == null) { Status.Text = "هذا الصنف غير متاح."; return; }
        var dialog = new AllocationWindow(row, sources, product.Balances) { Owner = this };
        if (dialog.ShowDialog() != true || !FitsInvoice(row, dialog.Parts.Count)) return;
        var updated = row with { Parts = dialog.Parts };
        rows[rows.IndexOf(row)] = updated;
        Basket.SelectedItem = updated;
        UpdateBasket();
        FocusScanner();
    }

    private void EditClick(object sender, RoutedEventArgs e)
    {
        if (Basket.SelectedItem is not CartRow row) return;
        var p = catalog.FirstOrDefault(x => x.Id == row.Id);
        if (p == null) { Status.Text = "هذا الصنف لم يعد متاحًا."; return; }
        Search.Text = p.Data.Sku; Products.SelectedItem = p; Quantity.Focus(); Quantity.SelectAll();
    }
    private void RemoveClick(object sender, RoutedEventArgs e)
    {
        if (Basket.SelectedItem is CartRow row) rows.Remove(row);
        LoadEditor();
        FocusScanner();
    }
    private void BasketSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateLineActions();

    private void UpdateLineActions()
    {
        if (RemoveLine != null)
            EditLine.IsEnabled = SplitLine.IsEnabled = RemoveLine.IsEnabled = pending == null && Basket?.SelectedItem is CartRow;
    }

    private void UpdateBasket()
    {
        CatalogPanel.IsEnabled = Refresh.IsEnabled = pending == null;
        UpdateLineActions();
        Confirm.Content = pending != null ? "التحقق بإعادة إرسال نفس الفاتورة" :
            offline ? "حفظ البيع محليًا" : "تأكيد البيع";
        if (ModeButton != null && SyncQueue != null)
        {
            ModeButton.IsEnabled = pending == null;
            SyncQueue.IsEnabled = seller != null && MyQueue.Any() && pending == null;
        }
        UndoEdit.Visibility = draftChanged ? Visibility.Visible : Visibility.Collapsed;
        Confirm.IsEnabled = rows.Count > 0 && !draftChanged;
        Total.Text = $"{rows.Sum(r => r.Subtotal):N2}";
        BasketCount.Text = $"{rows.Count} صنف · {rows.Sum(r => (long)r.Units)} قطعة";
        EmptyBasket.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void ConfirmClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (pending == null)
        {
            if (rows.Count == 0) return;
            var request = new CreateSaleDto { ClientSaleId = Guid.NewGuid(), InventoryLocationId = location!.Id,
                Lines = rows.SelectMany(r => r.Parts.Select(part => new CreateSaleLineDto
                {
                    ProductId = r.Id, PriceRevision = r.Revision, SellingUnitPrice = r.UnitPrice,
                    Quantity = part.Units, SourceLocationId = part.LocationId
                })).ToList() };
            if (offline)
            {
                QueueOffline(request);
                FocusScanner();
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(PendingPath)!);
            string temp = PendingPath + ".tmp";
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(request));
            File.Move(temp, PendingPath, overwrite: false);
            pending = request;
            UpdateBasket();
        }
        SaleDto sale;
        try { sale = await api.PostAsync<SaleDto>($"{SalesPath}/sales", pending); }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest)
        {
            File.Delete(PendingPath);
            pending = null;
            UpdateBasket();
            Status.Text = $"{ex.Message} راجع الأصناف وحدّث الأسعار والرصيد.";
            return;
        }
        File.Delete(PendingPath);
        ApplyLocalDebit(pending!);
        pending = null;
        SetLastReceipt(CashReceipt.Posted(sale, branch!.Name, seller!.FullName));
        RememberPosted(sale);
        DisplayRegister();
        rows.Clear();
        UpdateBasket();
        string receipt = $"تم البيع · {sale.Number} · {sale.Total:N2} ج.س";
        try { await RefreshRegisterAsync(); await LoadCatalog(); Status.Text = receipt; }
        catch (Exception) { Status.Text = receipt + " · تعذر تحديث العرض. اضغط تحديث الأسعار والرصيد."; }
        FocusScanner();
    });

    private async void LogoutClick(object sender, RoutedEventArgs e)
    {
        if ((rows.Count > 0 || draftChanged) && pending == null &&
            MessageBox.Show(this,"تجاهل مسودة الفاتورة وتسجيل الخروج؟","تسجيل الخروج",MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        await RunAsync(async () =>
        {
            try { await api.LogoutAsync(); }
            finally
            {
                historyDay = null;
                SetRegisterPicker(null);
                ReceiptSearch.Clear(); outbox.Clear(); syncIssues.Clear(); postedRegisterSales.Clear(); lastReceipt = null;
                PrintLast.IsEnabled = false; offline = showQueue = false;
                seller = null; branch = null; location = null; pending = null; rows.Clear(); catalog.Clear();
                FilterProducts();
                TodaySales.ItemsSource = null; sources.Clear(); Password.Clear(); Search.Clear(); Status.Text = ""; Operator.Text = "تسجيل دخول البائع";
                SalePanel.Visibility = ScopePanel.Visibility = Logout.Visibility = Visibility.Collapsed;
                LoginPanel.Visibility = Visibility.Visible;
            }
        });
    }
    public sealed class ProductChoice(CatalogProductDto data, decimal[] balances, IReadOnlyList<CatalogLocationDto> locations)
        : INotifyPropertyChanged
    {
        public CatalogProductDto Data { get; } = data;
        public decimal[] Balances { get; } = balances;
        public string PriceLabel => DefaultPrice(this) is decimal price ? $"{price:N2} ج.س" : "السعر غير محدد";
        public string InventoryLabel => string.Join(" · ", locations.Select((l, i) => $"{l.Name}: {Balances[i]:0.###}"))
            + $" · الإجمالي: {Available:0.###}";
        private BitmapSource? photo;
        public BitmapSource? Photo
        {
            get => photo;
            set { if (photo == value) return; photo = value; PropertyChanged?.Invoke(this, new(nameof(Photo))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
        public Guid Id => Data.Id;
        public string Name => Data.Name;
        public decimal Available => Balances.Sum();
        internal void Debit(int locationIndex, decimal amount)
        {
            Balances[locationIndex] = Math.Max(0m, Balances[locationIndex] - amount);
            PropertyChanged?.Invoke(this, new(nameof(InventoryLabel)));
        }
    }
    public sealed record Portion(Guid LocationId, string Name, int Units);
    public sealed record CartRow(Guid Id, string Name, decimal UnitPrice, int Revision, IReadOnlyList<Portion> Parts)
    {
        public int Units => Parts.Sum(p => p.Units);
        public decimal Subtotal => Units * UnitPrice;
        public string QuantityPrice => $"{Units} × {UnitPrice:N2}";
        public string AmountLabel => $"{Subtotal:N2} ج.س";
        public string Distribution => string.Join("، ", Parts.Select(p => $"{p.Name} × {p.Units}"));
    }
}
