using System.Windows.Controls;
using MarketApp.Cashier.Core.ViewModels;

namespace MarketApp.Cashier.Views;

public partial class WithdrawalsView : UserControl, IHasMainInput
{
    public WithdrawalsView() => InitializeComponent();
    public void FocusMain()
    {
        if (DataContext is WithdrawalsViewModel { IsNew: true }) { Amount.Focus(); Amount.SelectAll(); }
    }
}
