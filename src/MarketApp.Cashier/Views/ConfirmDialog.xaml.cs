using System.Windows.Controls;

namespace MarketApp.Cashier.Views;

public partial class ConfirmDialog : UserControl, IHasMainInput
{
    public ConfirmDialog() => InitializeComponent();
    public void FocusMain() => Confirm.Focus();
}
