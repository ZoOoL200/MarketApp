using System.Windows.Controls;

namespace MarketApp.Cashier.Views;

public partial class ReceiptDialog : UserControl, IHasMainInput
{
    public ReceiptDialog() => InitializeComponent();
    public void FocusMain() => NewInvoice.Focus();
}
