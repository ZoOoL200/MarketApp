using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MarketApp.Cashier.Core.ViewModels;

namespace MarketApp.Cashier.Views;

public partial class SaleView : UserControl, IHasMainInput
{
    private SaleViewModel? vm;

    public SaleView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as SaleViewModel);
        Unloaded += (_, _) => { ResultsPopup.IsOpen = false; Attach(null); };
        Loaded += (_, _) => Attach(DataContext as SaleViewModel);
        SearchBox.TextChanged += (_, _) => UpdatePopup();
        SearchBox.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(UpdatePopup);
        SearchBox.GotKeyboardFocus += (_, _) => UpdatePopup();
        // Seen before the boxes' own handlers (which drop letters), so the whole scanned code is kept.
        LinesScroll.AddHandler(PreviewTextInputEvent, new TextCompositionEventHandler(TrackBurst), true);
    }

    // ---- Barcode scanner while a quantity or price box has focus ----
    // A scanner types the whole code in a few milliseconds and ends with Enter; a person types far slower.
    private static readonly TimeSpan ScanGap = TimeSpan.FromMilliseconds(50);
    private const int MinScanLength = 4;
    private readonly StringBuilder burst = new();
    private long lastKey;
    private string beforeBurst = "";

    private void TrackBurst(object sender, TextCompositionEventArgs e)
    {
        if (e.OriginalSource is not TextBox box || string.IsNullOrEmpty(e.Text)) return;
        long now = Stopwatch.GetTimestamp();
        if (burst.Length > 0 && Stopwatch.GetElapsedTime(lastKey, now) > ScanGap) burst.Clear();
        if (burst.Length == 0) beforeBurst = box.Text;   // the value the box had before the scan started
        burst.Append(e.Text);
        lastKey = now;
    }

    /// <summary>Enter right after a fast burst: it was a scan, not a quantity or price. Restore the box and add the product.</summary>
    private bool TryTakeScan(TextBox box)
    {
        bool scan = burst.Length >= MinScanLength && Stopwatch.GetElapsedTime(lastKey) <= ScanGap * 4;
        string code = burst.ToString();
        burst.Clear();
        if (!scan || vm is null) return false;
        box.Text = beforeBurst;
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        vm.RefreshSummary();
        int lines = vm.Lines.Count;
        vm.AddScanned(code);
        if (vm.Lines.Count == lines) FocusMain();   // a new line focuses its own price box (OnLineAdded)
        return true;
    }

    private void Attach(SaleViewModel? next)
    {
        if (vm == next) return;
        if (vm is not null) vm.LineAdded -= OnLineAdded;
        vm = next;
        if (vm is not null) vm.LineAdded += OnLineAdded;
    }

    public void FocusMain()
    {
        if (!SearchBox.IsEnabled) return;
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void UpdatePopup()
    {
        bool open = vm is not null && SearchBox.IsKeyboardFocused && vm.Query.Trim().Length > 0;
        if (open)
        {
            // A popup is its own window: on a small screen give it the same scale as the main window (MainWindow.FitToScreen).
            double scale = MainWindow.UiScale;
            ResultsPopup.Width = SearchBox.ActualWidth * scale;
            if (ResultsPopup.Child is FrameworkElement child)
                child.LayoutTransform = scale < 0.995 ? new ScaleTransform(scale, scale) : Transform.Identity;
        }
        ResultsPopup.IsOpen = open;
    }

    private void SearchKeyDown(object sender, KeyEventArgs e)
    {
        if (vm is null) return;
        switch (e.Key)
        {
            case Key.Down: vm.MoveHighlight(1); e.Handled = true; break;
            case Key.Up: vm.MoveHighlight(-1); e.Handled = true; break;
            case Key.Enter:
                SearchBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                vm.AddHighlighted();
                e.Handled = true;
                break;
            case Key.Escape when vm.Query.Length > 0:
                vm.Query = "";
                e.Handled = true;
                break;
        }
    }

    private void ResultClicked(object sender, MouseButtonEventArgs e)
    {
        if (vm is null) return;
        if ((e.OriginalSource as DependencyObject) is { } source && ItemsControl.ContainerFromElement(Results, source) is ListBoxItem item
            && item.DataContext is Core.Sales.SellableProduct product)
            vm.Add(product);
    }

    /// <summary>A new line goes straight to its price box: the price is empty on purpose.</summary>
    private void OnLineAdded(SaleLineViewModel line)
    {
        ResultsPopup.IsOpen = false;
        Dispatcher.BeginInvoke(() =>
        {
            LinesScroll.ScrollToBottom();
            var price = FindPriceBox(line);
            if (price is null) { FocusMain(); return; }
            price.Focus();
            price.SelectAll();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private TextBox? FindPriceBox(SaleLineViewModel line)
    {
        foreach (var box in Descendants<TextBox>(LinesScroll))
            if (box.Name == "Price" && box.DataContext == line) return box;
        return null;
    }

    /// <summary>Enter in a quantity box commits it and moves to the same line's price box (quantity, then price).</summary>
    private void QuantityKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox box || box.DataContext is not SaleLineViewModel line) { LineBoxKeyDown(sender, e); return; }
        if (TryTakeScan(box)) { e.Handled = true; return; }
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        vm?.RefreshSummary();
        if (FindPriceBox(line) is { } price) { price.Focus(); price.SelectAll(); } else FocusMain();
        e.Handled = true;
    }

    /// <summary>Enter in a price box (or Escape in either box) commits it and goes back to search for the next item.</summary>
    private void LineBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape)) return;
        if (e.Key == Key.Enter && sender is TextBox scanned && TryTakeScan(scanned)) { e.Handled = true; return; }
        if (sender is TextBox box) box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        vm?.RefreshSummary();
        FocusMain();
        e.Handled = true;
    }

    private void SelectAll(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox box) box.Dispatcher.BeginInvoke(box.SelectAll);
    }

    internal static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T t) yield return t;
            foreach (var d in Descendants<T>(child)) yield return d;
        }
    }
}
