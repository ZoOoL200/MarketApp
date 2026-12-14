using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MarketApp.Cashier.Core.Sales;

namespace MarketApp.Cashier.Core.ViewModels;

public sealed partial class SaleViewModel : ScreenViewModel
{
    public SaleViewModel(ShellViewModel shell) : base(shell) { }
    public override Screen Key => Screen.Sale;
    public override string Title => "بيع";
    public override string Glyph => Glyphs.Sale;
    public override string FunctionKey => "F1";
    public override IReadOnlyList<KeyHint> Hints { get; } =
        [new("F2", "بحث"), new("↑↓", "اختيار"), new("Enter", "إضافة / التالي"), new("F12", "الدفع")];

    public Cart Cart { get; } = new();
    public ObservableCollection<SaleLineViewModel> Lines { get; } = [];
    public ObservableCollection<SellableProduct> Results { get; } = [];
    private readonly List<SaleLineViewModel> held = [];

    private string query = "";
    public string Query
    {
        get => query;
        set { if (SetProperty(ref query, value)) { Highlight = 0; Search(); } }
    }

    private int highlight;
    public int Highlight { get => highlight; set => SetProperty(ref highlight, value); }
    public bool ShowNoResults => Query.Trim().Length > 0 && Results.Count == 0;

    private void Search()
    {
        string q = Query.Trim();
        Results.ReplaceWith(q.Length == 0 ? [] : Shell.Context.Catalog.Values
            .Where(p => p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Sku.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => string.Equals(p.Sku, q, StringComparison.OrdinalIgnoreCase)).ThenBy(p => p.Name).Take(6));
        OnPropertyChanged(nameof(ShowNoResults));
    }

    public void MoveHighlight(int delta) { if (Results.Count > 0) Highlight = Math.Clamp(Highlight + delta, 0, Results.Count - 1); }

    /// <summary>Enter in the search box: an exact SKU/barcode adds at once, otherwise the highlighted result.</summary>
    public SaleLineViewModel? AddHighlighted()
    {
        var exact = ScanCode.Find(Shell.Context.Catalog.Values, Query);
        var pick = exact ?? (Highlight < Results.Count ? Results[Highlight] : null);
        return pick is null ? null : Add(pick);
    }

    /// <summary>
    /// A barcode scanned while a quantity or price box had focus (the view detects the fast key burst): the code is not a
    /// number for that box. It adds the scanned product, or shows that the code is unknown.
    /// </summary>
    public SaleLineViewModel? AddScanned(string code)
    {
        if (ScanCode.Find(Shell.Context.Catalog.Values, code) is { } product) return Add(product);
        Error = $"رمز غير معروف: {code.Trim()}";
        return null;
    }

    [RelayCommand]
    private void AddResult(SellableProduct product) => Add(product);

    /// <summary>Adds a product; a second scan adds one more. The view focuses the price of a new line.</summary>
    public SaleLineViewModel? Add(SellableProduct product)
    {
        Error = null;
        var existing = Lines.FirstOrDefault(l => l.Line.Product.Id == product.Id);
        try
        {
            var line = Cart.Add(Shell.Context.Catalog.GetValueOrDefault(product.Id) ?? product);
            Query = "";
            if (existing is not null) { existing.SyncQuantity(); Active = existing; RefreshSummary(); return existing; }
            var vm = new SaleLineViewModel(this, line, Lines.Count + 1);
            Lines.Add(vm);
            Active = vm;
            RefreshSummary();
            LineAdded?.Invoke(vm);
            return vm;
        }
        catch (InvalidOperationException e) { Error = e.Message; return null; }
    }

    /// <summary>Raised for a new line so the view can focus its price box.</summary>
    public event Action<SaleLineViewModel>? LineAdded;

    private SaleLineViewModel? active;
    public SaleLineViewModel? Active { get => active; set => SetProperty(ref active, value); }

    [RelayCommand]
    private void RemoveLine(SaleLineViewModel line)
    {
        Cart.Remove(line.Line);
        Lines.Remove(line);
        Renumber();
        RefreshSummary();
    }

    private void Renumber() { int i = 1; foreach (var l in Lines) l.Number = i++; }

    // ---------- summary panel ----------
    public int ItemCount => Lines.Count;
    public string QuantitySum => Fmt.Qty(Cart.Lines.Where(l => l.Quantity > 0).Sum(l => l.Quantity));
    public string TotalText => Fmt.Money(Cart.Total);
    private string? reason;
    /// <summary>Why the sale cannot be paid yet, or null when it can.</summary>
    public string? Reason { get => reason; private set => SetProperty(ref reason, value); }
    private bool reasonIsError;
    public bool ReasonIsError { get => reasonIsError; private set => SetProperty(ref reasonIsError, value); }
    public bool CanPay => Reason is null && !IsBusy;
    public bool HasHeld => held.Count > 0;
    public bool IsEmpty => Lines.Count == 0;
    public bool Blocked => !Shell.CanSell;

    public void RefreshSummary()
    {
        int bad = Lines.ToList().FindIndex(l => l.Line.QuantityProblem is not null || l.Line.PriceProblem is not null);
        int empty = Lines.ToList().FindIndex(l => l.Line.PriceMissing);
        (Reason, ReasonIsError) =
            !Shell.CanSell ? ("البيع متوقف حتى الاتصال بالإنترنت", true)
            : Lines.Count == 0 ? ("أضف صنفاً لبدء الفاتورة", false)
            : bad >= 0 ? ($"صحّح السطر {bad + 1} قبل الدفع", true)
            : empty >= 0 ? ($"اكتب سعر الوحدة في السطر {empty + 1}", false)
            : (null, false);
        OnPropertyChanged(nameof(ItemCount)); OnPropertyChanged(nameof(QuantitySum)); OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(CanPay)); OnPropertyChanged(nameof(HasHeld)); OnPropertyChanged(nameof(IsEmpty)); OnPropertyChanged(nameof(Blocked));
    }

    public override Task PrimaryAsync() { OpenPayment(); return Task.CompletedTask; }

    [RelayCommand]
    private void OpenPayment()
    {
        RefreshSummary();
        if (!CanPay) return;
        Shell.Dialog = new PaymentViewModel(Shell, this);
    }

    /// <summary>Park the current invoice (one at a time, stock is not reserved) or bring the parked one back.</summary>
    [RelayCommand]
    private void ToggleHold()
    {
        if (Lines.Count > 0 && held.Count == 0)
        {
            held.AddRange(Lines); Lines.Clear(); Cart.Clear();
            Shell.ShowToast("عُلّقت الفاتورة. الكميات غير محجوزة.");
        }
        else if (Lines.Count == 0 && held.Count > 0)
        {
            foreach (var l in held) { Cart.Restore(l.Line); Lines.Add(l); }
            held.Clear();
            Cart.Refresh(Shell.Context.Catalog);
            foreach (var l in Lines) l.Refresh();
            Shell.ShowToast("استُعيدت الفاتورة المعلّقة. راجع الأسعار قبل الدفع.");
        }
        RefreshSummary();
    }

    /// <summary>Asks first, in the app's own dialog.</summary>
    [RelayCommand]
    private void AskClear()
    {
        if (Lines.Count == 0) return;
        Shell.Dialog = new ConfirmDialogViewModel(Shell, "إلغاء الفاتورة", "ستُحذف كل الأصناف من الفاتورة الحالية.",
            "الإجمالي", Fmt.Sdg(Cart.Total), [("الأصناف", Lines.Count.ToString())], "نعم، ألغِ الفاتورة",
            () => { Clear(); return Task.CompletedTask; }, danger: true);
    }

    [RelayCommand]
    private void Clear() { Lines.Clear(); Cart.Clear(); Active = null; RefreshSummary(); }

    internal void Completed()
    {
        Lines.Clear(); Cart.Clear(); Active = null; Query = "";
        RefreshSummary();
    }
}

/// <summary>One invoice line as typed: quantity and price stay text so errors can show while typing.</summary>
public sealed partial class SaleLineViewModel : ObservableObject
{
    private readonly SaleViewModel sale;
    public SaleLineViewModel(SaleViewModel sale, CartLine line, int number)
    {
        this.sale = sale; Line = line; this.number = number;
        quantityText = Fmt.Qty(line.Quantity);
    }

    public CartLine Line { get; }
    private int number;
    public int Number { get => number; set => SetProperty(ref number, value); }
    public string Name => Line.Product.Name;
    public string Sku => Line.Product.Sku;
    public string AvailableText => $"متاح {Fmt.Qty(Line.Product.Available)}";
    public string MinimumText => Line.Product.MinimumPrice is decimal m ? $"الحد الأدنى {Fmt.Money(m)}" : "لا يوجد سعر معتمد";

    private string quantityText;
    public string QuantityText
    {
        get => quantityText;
        set
        {
            if (!SetProperty(ref quantityText, value)) return;
            decimal q = Fmt.Parse(value) ?? 0;
            // Keep the typed precision visible to the 3-decimal rule.
            if (Fmt.Decimals(value) > 3) q += 0.0001m;
            sale.Cart.SetQuantity(Line, q);
            Changed();
        }
    }

    private string priceText = "";
    public string PriceText
    {
        get => priceText;
        set
        {
            if (!SetProperty(ref priceText, value)) return;
            // Text that is not a number counts as 0 so the minimum-price error shows.
            sale.Cart.SetPrice(Line, string.IsNullOrWhiteSpace(value) ? null : Fmt.Parse(value) ?? 0);
            Changed();
        }
    }

    public string? QuantityError => Line.QuantityProblem;
    public string? PriceError => Line.PriceProblem;
    public bool HasError => QuantityError is not null || PriceError is not null;
    /// <summary>The red notice under the row (design shows the price rule there).</summary>
    public string? RowError => PriceError ?? QuantityError;
    public string TotalText => Line.IsValid ? Fmt.Money(Line.Total) : "—";

    [RelayCommand]
    private void Increase() => Step(1);
    [RelayCommand]
    private void Decrease() => Step(-1);

    private void Step(int delta)
    {
        int decimals = Fmt.Decimals(QuantityText);
        decimal q = Math.Max(0, (Fmt.Parse(QuantityText) ?? 0) + delta);
        QuantityText = decimals > 0 ? q.ToString("F" + Math.Min(decimals, 3), System.Globalization.CultureInfo.InvariantCulture) : Fmt.Qty(q);
    }

    internal void SyncQuantity() { quantityText = Fmt.Qty(Line.Quantity); OnPropertyChanged(nameof(QuantityText)); Changed(); }
    internal void Refresh() => Changed();

    private void Changed()
    {
        OnPropertyChanged(nameof(QuantityError)); OnPropertyChanged(nameof(PriceError)); OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(RowError)); OnPropertyChanged(nameof(TotalText)); OnPropertyChanged(nameof(AvailableText));
        OnPropertyChanged(nameof(MinimumText));
        sale.Active = this;
        sale.RefreshSummary();
    }
}
