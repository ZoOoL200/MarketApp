using System.ComponentModel;
using System.Windows.Controls;
using MarketApp.Cashier.Core.ViewModels;

namespace MarketApp.Cashier.Views;

public partial class PaymentDialog : UserControl, IHasMainInput
{
    public PaymentDialog()
    {
        InitializeComponent();
        // Fit the dialog to the window (1366×768 PCs): the body scrolls only if it must, the buttons never move.
        Loaded += (_, _) => FitToWindow();
        SizeChanged += (_, _) => FitToWindow();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is INotifyPropertyChanged old) old.PropertyChanged -= MethodChanged;
            if (e.NewValue is INotifyPropertyChanged next) next.PropertyChanged += MethodChanged;
        };
    }

    private void MethodChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PaymentViewModel.Method)) Dispatcher.BeginInvoke(FocusMain);
    }

    /// <summary>Focus the box that matters for the chosen method.</summary>
    public void FocusMain()
    {
        if (DataContext is not PaymentViewModel vm) return;
        TextBox box = vm.IsCash ? Received : vm.IsMixed ? CashPart : Reference;
        box.Focus();
        box.SelectAll();
    }

    private void FitToWindow()
    {
        if (System.Windows.Window.GetWindow(this) is not { } window) return;
        // title bar 44 + banner 40 + footer ~84 + breathing room
        Body.MaxHeight = Math.Max(240, window.ActualHeight - 44 - 40 - 84 - 32);
    }
}
