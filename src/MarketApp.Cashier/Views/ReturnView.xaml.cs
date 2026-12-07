using System.Windows.Controls;
using System.Windows.Input;
using MarketApp.Cashier.Core.ViewModels;

namespace MarketApp.Cashier.Views;

public partial class ReturnView : UserControl, IHasMainInput
{
    public ReturnView() => InitializeComponent();

    public void FocusMain() { Number.Focus(); Number.SelectAll(); }

    private void NumberKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not ReturnViewModel vm) return;
        Number.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        vm.FindCommand.Execute(null);
        e.Handled = true;
    }
}
