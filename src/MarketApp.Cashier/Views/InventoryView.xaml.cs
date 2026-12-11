using System.Windows.Controls;
using System.Windows.Input;

namespace MarketApp.Cashier.Views;

public partial class InventoryView : UserControl, IHasMainInput
{
    public InventoryView() => InitializeComponent();
    public void FocusMain() { SearchBox.Focus(); SearchBox.SelectAll(); }
    private void SearchKeyDown(object sender, KeyEventArgs e) => ViewKeys.MoveSelection(List, e);
    private void PrintLabel(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is not Core.ViewModels.InventoryViewModel { Selected: { } row }) return;
        try { Printing.SkuLabel.Print(System.Windows.Window.GetWindow(this)!, row.Sku); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Printing.PrintSystemException) { System.Windows.MessageBox.Show(ex.Message, "طباعة ملصق", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning); }
    }

    private void RowDoubleClick(object sender, MouseButtonEventArgs e) =>
        (DataContext as Core.ViewModels.InventoryViewModel)?.AddToInvoiceCommand.Execute(null);
}
