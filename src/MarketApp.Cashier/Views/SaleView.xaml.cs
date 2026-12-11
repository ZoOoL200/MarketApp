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

    private void UpdatePopup() =>
        ResultsPopup.IsOpen = vm is not null && SearchBox.IsKeyboardFocused && vm.Query.Trim().Length > 0;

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
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        vm?.RefreshSummary();
        if (FindPriceBox(line) is { } price) { price.Focus(); price.SelectAll(); } else FocusMain();
        e.Handled = true;
    }

    /// <summary>Enter in a price box (or Escape in either box) commits it and goes back to search for the next item.</summary>
    private void LineBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape)) return;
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
