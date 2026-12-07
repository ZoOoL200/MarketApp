using System.Windows.Controls;

namespace MarketApp.Cashier.Views;

public partial class ExpensesView : UserControl, IHasMainInput
{
    public ExpensesView() => InitializeComponent();
    public void FocusMain() { Amount.Focus(); Amount.SelectAll(); }
}
