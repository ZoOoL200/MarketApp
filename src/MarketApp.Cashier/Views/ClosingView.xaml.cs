using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace MarketApp.Cashier.Views;

public partial class ClosingView : UserControl, IHasMainInput
{
    public ClosingView() => InitializeComponent();

    public void FocusMain()
    {
        if (!Counted.IsEnabled) return;
        Counted.Focus();
        Counted.SelectAll();
        // Focusing the box scrolls it into view, which hid the screen title. When the box
        // fits with the page at the top, keep the page at the top so the title stays visible.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            var bottom = Counted.TransformToAncestor(Scroller).Transform(new Point(0, Counted.ActualHeight)).Y + Scroller.VerticalOffset;
            if (bottom <= Scroller.ViewportHeight) Scroller.ScrollToTop();
        });
    }
}
