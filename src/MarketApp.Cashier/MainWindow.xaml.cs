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
        Closing += (_, args) =>
        {
            if (heldDraft.Count > 0 && MessageBox.Show(this,
                "ستفقد الفاتورة المعلّقة عند الإغلاق. هل تريد المتابعة؟", "إغلاق الكاشير",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                args.Cancel = true;
        };
        monitor.Tick += MonitorConnection;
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
        Loaded += (_, _) =>
        {
            CompactNav.IsChecked = ActualWidth < 1100;
            Username.Focus();
        };
        SizeChanged += (_, args) =>
        {
            if (args.WidthChanged && args.NewSize.Width < 1020 && args.PreviousSize.Width >= 1020)
                CompactNav.IsChecked = true;
        };
        Closed += (_, _) => { monitor.Stop(); photoLoad?.Cancel(); api.Dispose(); };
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
        Brush("CanvasBrush", "#EDF9F1", "#101B16");
        Brush("CardBrush", "#FFFFFF", "#1B2A24");
        Brush("TintBrush", "#DFF7E8", "#184936");
        Brush("LineBrush", "#D9E4DE", "#41594E");
        Brush("InkBrush", "#172C25", "#EDF8F2");
        Brush("MutedBrush", "#52685D", "#B1C8BD");
        Brush("FocusBrush", "#096345", "#87DFB4");
        Brush("AccentBrush", "#08784C", "#096345");
        Brush("ErrorBrush", "#A32631", "#FFB8BE");
    }

    private void WindowKey(object sender, KeyEventArgs e)
    {
        if (ReviewOverlay.IsVisible)
        {
            if (e.Key == Key.Escape) { e.Handled = true; CloseReview(); }
            return;
        }
        if (e.Key == Key.F2 && LabelsPane.IsVisible)
        {
            e.Handled = true;
            LabelQuery.Focus();
            LabelQuery.SelectAll();
            return;
        }
        if (busy || !CheckoutPane.IsVisible || Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key == Key.F9 && !e.IsRepeat && Confirm.IsEnabled && pending == null && !Price.IsKeyboardFocused && !Quantity.IsKeyboardFocused)
        {
            e.Handled = true;
            ReviewClick(Confirm, e);
            return;
        }
        if (!CatalogPanel.IsEnabled) return;
        if (e.Key == Key.Escape)
        {
            if (LineEditor.IsVisible) FinishEditing();
            else ClearSearchClick(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.F2)
        {
            FocusScanner();
            e.Handled = true;
        }
    }

    private void UsernameKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Password.Focus();
    }

    private void ClearSearchClick(object sender, RoutedEventArgs e)
    {
        Products.SelectedItem = null;
        Search.Clear();
        ProductQuery.Clear();
        Status.Text = "";
        FocusScanner();
    }

    private void ProductKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.FocusedElement is Button || Products.SelectedItem is not ProductChoice product) return;
        e.Handled = true;
        AddOne(product);
    }

    private void FocusScanner()
    {
        if (busy) { focusScannerAfterRun = true; return; }
        if (!CheckoutPane.IsVisible || pending != null) return;
        if (draftChanged) { Quantity.Focus(); return; }
        Search.Focus();
        Search.SelectAll();
    }

    private void EditorKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || pending != null) return;
        e.Handled = true;
        AddClick(sender, e);
    }

    private async Task RunAsync(Func<Task> action, bool keepSearchFocus = false)
    {
        if (busy) return;
        busy = true;
        BusyBar.Visibility = Visibility.Visible;
        BusyBar.IsIndeterminate = true;
        Logout.IsEnabled = false;
        if (keepSearchFocus)
        {
            WorkspaceNav.IsEnabled = BranchTools.IsEnabled = false;
            RegisterDayTools.IsEnabled = false;
        }
        else
            Forms.IsEnabled = false;
        Status.Text = "جارٍ الاتصال…";
        try { await action(); }
        catch (HttpRequestException e) when (e.StatusCode == null)
        { Status.Text = "تعذر الاتصال بخادم المبيعات. تحقق من عنوان الخادم والاتصال به."; }
        catch (TaskCanceledException) { Status.Text = "انتهت مهلة الاتصال. تحقق من الشبكة وأعد المحاولة."; }
        catch (Exception e) { Status.Text = e.Message; }
        finally
        {
            busy = false;
            BusyBar.IsIndeterminate = false;
            BusyBar.Visibility = Visibility.Collapsed;
            if (keepSearchFocus)
            {
                WorkspaceNav.IsEnabled = BranchTools.IsEnabled = true;
                RegisterDayTools.IsEnabled = !offline;
            }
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
        if (!seller.Roles.Contains("Seller") && !IsManager)
        {
            await api.LogoutAsync();
            throw new InvalidOperationException("تحتاج إلى دور بائع أو مدير فرع لفتح الكاشير.");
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
                    return new Portion(id, name, l.Quantity);
                }).ToList();
                rows.Add(new(group.Key, product?.Name ?? "صنف من الفاتورة المعلقة",
                    first.SellingUnitPrice, first.PriceRevision, parts));
            }
        Operator.Text = $"{seller!.FullName}   ·   {branch.Name}   ·   {location.Name}";
        ReturnsNav.Visibility = CanReadReturns ? Visibility.Visible : Visibility.Collapsed;
        BranchNav.Visibility = IsManager ? Visibility.Visible : Visibility.Collapsed;
        BranchSite.ItemsSource = sources;
        BranchSite.SelectedIndex = 0;
        SelectWorkspace(SaleNav);
        ScopePanel.Visibility = Visibility.Collapsed;
        SalePanel.Visibility = Visibility.Visible;
        UpdateBasket();
        monitor.Start();
        FocusScanner();
    });

    private async Task LoadCatalog()
    {
        var policy = await api.GetAsync<RegisterPolicyDto>("api/branch-requests/policy");
        if (policy.Hours is < 1 or > 24) throw new InvalidOperationException("مهلة البيع غير صالحة.");
        var stock = await api.PagesAsync<CatalogStockDto>($"{SalesPath}/catalog/stock");
        var balances = stock.ToDictionary(x => (x.ProductId, x.InventoryLocationId), x => x.Quantity);
        foreach (var entry in outbox)
            foreach (var line in entry.Submission.Sale.Lines)
            {
                var key = (line.ProductId, line.SourceLocationId ?? entry.Submission.Sale.InventoryLocationId);
                balances[key] = Math.Max(0, balances.GetValueOrDefault(key) - line.Quantity);
            }
        var products = await api.PagesAsync<CatalogProductDto>($"{SalesPath}/catalog");
        allowedAge = TimeSpan.FromHours(policy.Hours);
        priceAge.Restart();
        validUntil = DateTime.UtcNow + allowedAge;
        catalog = products.Select(p => new ProductChoice(p,
            sources.Select(l => balances.GetValueOrDefault((p.Id, l.Id))).ToArray(), sources)).ToList();
        RebuildCategories();
        if (LabelsPane.IsVisible) RefreshLabels();
        Status.Text = "تم تحديث الأصناف وأرصدة مواقع الفرع.";
    }

    private Task RefreshRegisterAsync() => LoadRegisterAsync(historyDay);

    private async void RefreshClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        await LoadCatalog();
        await RefreshRegisterAsync();
        FocusScanner();
    });

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (Search.Text.Length > 0 && ProductQuery.Text.Length > 0)
        {
            ProductQuery.Clear();
            return;
        }
        if (Categories?.SelectedIndex > 0 && (Search.Text.Length > 0 || ProductQuery.Text.Length > 0))
            Categories.SelectedIndex = 0;
        else FilterProducts();
    }
    private void FilterProducts()
    {
        if (Products == null || Categories == null) return;
        string term = (Search.Text.Length > 0 ? Search.Text : ProductQuery.Text).Trim();
        var category = Categories.SelectedIndex > 0 ? Categories.SelectedItem as string : null;
        filtered = catalog.Where(p => (category == null || p.Data.CategoryName == category) && Matches(p, term))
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
        EmptyCatalog.Visibility = page.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyCatalog.Text = catalog.Count == 0 ? "لا توجد أصناف في هذا الفرع." : "لا توجد نتائج. جرّب اسمًا آخر أو امسح البحث.";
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
        PrintFor(product);
    }

    private void PrintFor(ProductChoice product)
    {
        try
        {
            int copies = SkuLabel.Print(this, product.Data.Sku);
            if (copies > 0)
                Status.Text = $"أُرسل ملصق {product.Data.Sku} إلى الطابعة. عدد النسخ: {copies}";
        }
        catch (Exception ex) { Status.Text = $"تعذرت طباعة الملصق. {ex.Message}"; }
        finally
        {
            if (LabelsPane.IsVisible) { LabelQuery.Focus(); LabelQuery.SelectAll(); }
            else FocusScanner();
        }
    }
    private void DraftChanged(object sender, TextChangedEventArgs e)
    {
        if (Products?.SelectedItem == null || UndoEdit == null || LineEditor.Visibility != Visibility.Visible) return;
        EditorError.Visibility = Visibility.Collapsed;
        draftChanged = true;
        UpdateBasket();
    }
    private void UndoClick(object sender, RoutedEventArgs e) => FinishEditing();
    private void ProductChanged(object sender, SelectionChangedEventArgs e)
    {
        LineEditor.Visibility = Visibility.Collapsed;
        LoadEditor();
    }
    private void LoadEditor()
    {
        if (UndoEdit == null || Total == null || EmptyBasket == null || Confirm == null) return;
        EditorError.Visibility = Visibility.Collapsed;
        PrintLabel.IsEnabled = Products.SelectedItem is ProductChoice;
        if (Products.SelectedItem is not ProductChoice p)
        { PriceHint.Text = ""; Price.Clear(); draftChanged = false; UpdateBasket(); return; }
        var row = rows.FirstOrDefault(x => x.Id == p.Id);
        SaveLine.Content = row == null ? "إضافة للفاتورة" : "حفظ التعديل";
        Quantity.Text = (row?.Units ?? 1).ToString("0.00#");
        Price.Text = (row?.UnitPrice ?? DefaultPrice(p))?.ToString("0.00") ?? "";
        PriceHint.Text = p.Data.MinimumSellingPrice is decimal min
            ? $"المتاح {p.Available:0.00} قطعة  ·  الحد الأدنى {CashFloor(min):N2} ج.س"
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
        if (pending != null) return;
        if (e.Key == Key.Down && Products.Items.Count > 0)
        {
            e.Handled = true;
            Products.SelectedIndex = 0;
            Products.ScrollIntoView(Products.SelectedItem);
            Products.UpdateLayout();
            (Products.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();
            return;
        }
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        string code = ((TextBox)sender).Text.Trim();
        var match = catalog.FirstOrDefault(p => p.Data.Sku.Equals(code, StringComparison.OrdinalIgnoreCase));
        if (match == null)
        {
            Status.Text = "اختر الصنف من النتائج أو امسح رمز SKU كاملًا.";
            FocusScanner();
            return;
        }
        AddOne(match);
    }

    private void AddOne(ProductChoice match)
    {
        if (pending != null || busy || draftChanged) return;
        if (match.Available <= 0 || match.Data.MinimumSellingPrice == null)
        {
            Status.Text = match.Available <= 0 ? "نفد رصيد هذا المنتج في الفرع." : "لم يُحدّد سعر البيع لهذا المنتج.";
            FocusScanner();
            return;
        }
        var existing = rows.FirstOrDefault(x => x.Id == match.Id);
        Products.SelectedItem = match;
        if (StoreLine(match, (existing?.Units ?? 0) + 1, existing?.UnitPrice ?? DefaultPrice(match)))
            FinishEditing();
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
        LineEditor.Visibility = Visibility.Visible;
        UndoEdit.Visibility = Visibility.Visible;
        EditorError.Text = Status.Text = message;
        EditorError.Visibility = Visibility.Visible;
        field.Focus();
        field.SelectAll();
    }

    private void AddClick(object sender, RoutedEventArgs e)
    {
        if (Products.SelectedItem is not ProductChoice p) { Status.Text = "اختر صنفًا أولًا."; Search.Focus(); return; }
        if (!decimal.TryParse(NormalizeNumber(Quantity.Text), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var units)) { ShowEditorError(Quantity, "أدخل كمية صحيحة."); return; }
        if (!decimal.TryParse(NormalizeNumber(Price.Text), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var price))
        { ShowEditorError(Price, "أدخل سعرًا صالحًا."); return; }
        if (StoreLine(p, units, price)) FinishEditing();
    }
    private bool StoreLine(ProductChoice p, decimal units, decimal? price)
    {
        if (pending != null) return false;
        if (units <= 0 || decimal.Round(units, 3) != units || units > 1000000 || units > p.Available)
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
        SaveLine.Content = "حفظ التعديل";
        Quantity.Text = units.ToString("0.00#");
        draftChanged = false;
        Basket.SelectedItem = updated;
        RevealLine(updated);
        UpdateBasket();
        Status.Text = $"تم تحديث {p.Name} في الفاتورة.";
        return true;
    }

    private List<Portion> Allocate(ProductChoice product, decimal units, IReadOnlyList<Portion> existing)
    {
        var result = new decimal[sources.Count];
        decimal remaining = units;
        // Retain the seller's choices, then take any extra units from the preferred source first.
        for (int i = 0; i < sources.Count; i++)
        {
            decimal previous = existing.FirstOrDefault(p => p.LocationId == sources[i].Id)?.Units ?? 0;
            result[i] = Math.Min(Math.Min(previous, remaining), product.Balances[i]);
            remaining -= result[i];
        }
        for (int i = 0; remaining > 0 && i < sources.Count; i++)
        {
            decimal extra = Math.Min(remaining, product.Balances[i] - result[i]);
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
        if (dialog.ShowDialog() != true || !FitsInvoice(row, dialog.Parts.Count))
        {
            FocusScanner();
            return;
        }
        var updated = row with { Parts = dialog.Parts };
        rows[rows.IndexOf(row)] = updated;
        Basket.SelectedItem = updated;
        UpdateBasket();
        FocusScanner();
    }

    private void AdjustUnits(int delta)
    {
        if (pending != null || draftChanged || Basket.SelectedItem is not CartRow row) return;
        decimal units = row.Units + delta;
        if (units <= 0) return;
        var product = catalog.FirstOrDefault(item => item.Id == row.Id);
        if (product == null) { Status.Text = "الصنف غير متاح. حدّث الرصيد."; return; }
        Search.Text = product.Data.Sku;
        Products.SelectedItem = product;
        LoadEditor();
        if (StoreLine(product, units, row.UnitPrice)) FinishEditing();
    }

    private void EditClick(object sender, RoutedEventArgs e)
    {
        if (Basket.SelectedItem is not CartRow row) return;
        var p = catalog.FirstOrDefault(x => x.Id == row.Id);
        if (p == null) { Status.Text = "هذا الصنف لم يعد متاحًا."; return; }
        Search.Text = p.Data.Sku;
        Products.SelectedItem = p;
        LoadEditor();
        LineEditor.Visibility = Visibility.Visible;
        UndoEdit.Visibility = Visibility.Visible;
        Quantity.Focus();
        Quantity.SelectAll();
    }
    private void RemoveClick(object sender, RoutedEventArgs e)
    {
        if (Basket.SelectedItem is CartRow row) rows.Remove(row);
        FinishEditing();
        UpdateBasket();
    }
    private void CartAction(object sender, RoutedEventArgs e)
    {
        if (busy || pending != null || draftChanged || sender is not Button { DataContext: CartRow line, Tag: string action }) return;
        Basket.SelectedItem = line;
        switch (action)
        {
            case "Plus": AdjustUnits(1); break;
            case "Minus": AdjustUnits(-1); break;
            case "Edit": EditClick(sender, e); break;
            case "Split": SplitClick(sender, e); break;
            case "Remove": RemoveClick(sender, e); break;
        }
    }

    private void UpdateBasket()
    {
        CatalogPanel.IsEnabled = pending == null;
        Basket.IsEnabled = pending == null && !draftChanged;
        Confirm.Content = pending != null ? "التحقق بإعادة إرسال نفس الفاتورة" :
            offline ? "حفظ البيع محليًا  ·  F9" : "إتمام البيع  ·  F9";
        if (ModeButton != null && SyncQueue != null)
        {
            ModeButton.IsEnabled = pending == null;
            SyncQueue.IsEnabled = seller != null && MyQueue.Any() && pending == null;
        }
        UndoEdit.Visibility = VisibleWhen(draftChanged || LineEditor.Visibility == Visibility.Visible);
        bool canChange = pending == null && !draftChanged;
        HoldDraft.Visibility = VisibleWhen(pending == null);
        VoidDraft.IsEnabled = canChange && rows.Count > 0;
        HoldDraft.Content = heldDraft.Count > 0 ? "استعادة (١)" : "تعليق";
        HoldDraft.ToolTip = heldDraft.Count == 0 ? "تعليق الفاتورة مؤقتًا خلال الجلسة" :
            "أكمل الفاتورة الحالية أو ألغها لاستعادة المسودة";
        HoldDraft.IsEnabled = canChange && ((rows.Count > 0) != (heldDraft.Count > 0));
        ProductQuery.IsEnabled = Search.IsEnabled = Products.IsEnabled = Categories.IsEnabled = ClearQuery.IsEnabled = !draftChanged;
        Refresh.IsEnabled = pending == null && !draftChanged;
        Prev.IsEnabled = !draftChanged && pageIndex > 0;
        Next.IsEnabled = !draftChanged && (pageIndex + 1) * PageSize < filtered.Count;
        Confirm.IsEnabled = rows.Count > 0 && !draftChanged && (!offline || Remaining > TimeSpan.Zero || pending != null);
        Total.Text = $"{rows.Sum(r => r.Subtotal):N2}";
        BasketCount.Text = $"{rows.Count} صنف · {rows.Sum(r => r.Units):0.00} قطعة";
        EmptyBasket.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void ConfirmClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (draftChanged) return;
        if (pending == null)
        {
            if (rows.Count == 0 || !ValidateDraft()) return;
            var request = new CreateSaleDto { ClientSaleId = Guid.NewGuid(), InventoryLocationId = location!.Id,
                Lines = rows.SelectMany(r => r.Parts.Select(part => new CreateSaleLineDto
                {
                    ProductId = r.Id, PriceRevision = r.Revision, SellingUnitPrice = r.UnitPrice,
                    Quantity = part.Units, SourceLocationId = part.LocationId
                })).ToList(),
                // BR-FIN-07: Bankak by default, one tick for cash. Mixed payment comes with the new cashier design.
                Payment = new() { Method = PayCash.IsChecked == true
                    ? MarketApp.Domain.Enums.PaymentMethod.Cash : MarketApp.Domain.Enums.PaymentMethod.Bankak } };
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
        PayCash.IsChecked = false;
        ProductQuery.Clear();
        Products.SelectedItem = null;
        Search.Clear();
        UpdateBasket();
        string receipt = $"تم البيع · {sale.Number} · {sale.Total:N2} ج.س";
        try { await RefreshRegisterAsync(); await LoadCatalog(); Status.Text = receipt; }
        catch (Exception) { Status.Text = receipt + " · تعذر تحديث العرض. اضغط تحديث الأسعار والرصيد."; }
        FocusScanner();
    });

    private async void LogoutClick(object sender, RoutedEventArgs e)
    {
        if ((heldDraft.Count > 0 || ((rows.Count > 0 || draftChanged) && pending == null)) &&
            MessageBox.Show(this,"تجاهل المسودات الحالية والمعلّقة وتسجيل الخروج؟","تسجيل الخروج",MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        await RunAsync(async () =>
        {
            try { await api.LogoutAsync(); }
            finally
            {
                heldDraft.Clear();
                ProductQuery.Clear();
                LabelQuery.Clear();
                LabelRows.ItemsSource = null;
                Categories.ItemsSource = null;
                monitor.Stop(); manualOffline = false; ResetBranch(); historyDay = null;
                SetRegisterPicker(null);
                ReceiptSearch.Clear(); outbox.Clear(); syncIssues.Clear(); postedRegisterSales.Clear(); lastReceipt = null;
                PrintLast.IsEnabled = false; offline = showQueue = false;
                seller = null; branch = null; location = null; pending = null; rows.Clear(); catalog.Clear();
                FilterProducts();
                TodaySales.ItemsSource = null; sources.Clear(); Password.Clear(); Search.Clear(); Status.Text = ""; Operator.Text = "تسجيل الدخول";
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
        public string StockSummary => Available <= 0 ? "نفد المخزون" :
            locations.Count == 2 ? $"{locations[0].Name} {Balances[0]:0.00} · {locations[1].Name} {Balances[1]:0.00}" :
            $"المتاح {Available:0.00}";
        public string InventoryLabel => string.Join(" · ", locations.Select((l, i) => $"{l.Name}: {Balances[i]:0.00}"))
            + $" · الإجمالي: {Available:0.00}";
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
            PropertyChanged?.Invoke(this, new(nameof(StockSummary)));
        }
    }
    public sealed record Portion(Guid LocationId, string Name, decimal Units);
    public sealed record CartRow(Guid Id, string Name, decimal UnitPrice, int Revision, IReadOnlyList<Portion> Parts)
    {
        public decimal Units => Parts.Sum(p => p.Units);
        public bool CanDecrease => Units > 1;
        public decimal Subtotal => Units * UnitPrice;
        public string QuantityPrice => $"{Units:0.00} × {UnitPrice:N2}";
        public string AmountLabel => $"{Subtotal:N2} ج.س";
        public string Distribution => string.Join("، ", Parts.Select(p => $"{p.Name} × {p.Units:0.00}"));
    }
}
