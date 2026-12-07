using System.Windows.Controls;

namespace MarketApp.Cashier.Views;

public partial class ClosingView : UserControl, IHasMainInput
{
    public ClosingView() => InitializeComponent();
    public void FocusMain() { if (Counted.IsEnabled) { Counted.Focus(); Counted.SelectAll(); } }
}
