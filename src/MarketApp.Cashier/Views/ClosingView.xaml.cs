using System.Windows;
using System.Windows.Controls;

namespace MarketApp.Cashier.Views;

public partial class ClosingView : UserControl, IHasMainInput
{
    private bool opening;

    public ClosingView()
    {
        InitializeComponent();
        // Focusing the count box on open must not scroll the page and cut off the header.
        Counted.RequestBringIntoView += (_, e) => { if (opening) e.Handled = true; };
    }

    public void FocusMain()
    {
        if (!Counted.IsEnabled) return;
        opening = true;
        try { Counted.Focus(); Counted.SelectAll(); }
        finally { Dispatcher.BeginInvoke(() => opening = false, System.Windows.Threading.DispatcherPriority.Background); }
    }
}
