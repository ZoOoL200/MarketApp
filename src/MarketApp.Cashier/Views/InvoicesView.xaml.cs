using System.Windows.Controls;
using System.Windows.Input;

namespace MarketApp.Cashier.Views;

public partial class InvoicesView : UserControl, IHasMainInput
{
    public InvoicesView() => InitializeComponent();
    public void FocusMain() { SearchBox.Focus(); SearchBox.SelectAll(); }
    private void SearchKeyDown(object sender, KeyEventArgs e) => ViewKeys.MoveSelection(List, e);
}
