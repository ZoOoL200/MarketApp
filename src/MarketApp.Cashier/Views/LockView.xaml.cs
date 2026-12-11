using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MarketApp.Cashier.Core.Device;
using MarketApp.Cashier.Core.ViewModels;

namespace MarketApp.Cashier.Views;

/// <summary>
/// Sign-in / lock screen. The design shows a 4-digit PIN, but the API signs in with user name + password only,
/// so the password is asked here (see PR notes).
/// </summary>
public partial class LockView : UserControl, IHasMainInput
{
    public LockView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is INotifyPropertyChanged old) old.PropertyChanged -= VmChanged;
            if (e.NewValue is INotifyPropertyChanged next) next.PropertyChanged += VmChanged;
        };
    }

    private LockViewModel? Vm => DataContext as LockViewModel;

    // The view model clears the password after sign-in or when another account is chosen.
    private void VmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LockViewModel.Password) && Vm is { Password: "" } && PasswordBox.Password.Length > 0)
            PasswordBox.Clear();
    }

    public void FocusMain()
    {
        if (Vm is { IsOtherAccount: true } vm && vm.UserName.Length == 0) UserBox.Focus();
        else PasswordBox.Focus();
    }

    private void AccountClicked(object sender, RoutedEventArgs e) => Dispatcher.BeginInvoke(FocusMain);

    private void PasswordChanged(object sender, RoutedEventArgs e) { if (Vm is { } vm) vm.Password = PasswordBox.Password; }

    private void PasswordKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Vm is not { } vm) return;
        vm.SignInCommand.Execute(null);
        e.Handled = true;
    }

    private void EditServer(object sender, RoutedEventArgs e)
    {
        ServerBox.Text = Vm?.ServerAddress ?? "";
        ServerLine.Visibility = Visibility.Collapsed;
        ServerEditor.Visibility = Visibility.Visible;
        ServerBox.Focus();
    }

    private void CancelServer(object sender, RoutedEventArgs e)
    {
        ServerEditor.Visibility = Visibility.Collapsed;
        ServerLine.Visibility = Visibility.Visible;
        ServerError.Visibility = Visibility.Collapsed;
    }

    /// <summary>Each server keeps its own data folder (outbox, catalog), so the app restarts on the new address.</summary>
    private void SaveServer(object sender, RoutedEventArgs e)
    {
        Uri server;
        try { server = DeviceStore.ParseServer(ServerBox.Text.Trim()); }
        catch (Exception ex) when (ex is FormatException or ArgumentException or UriFormatException)
        {
            ServerError.Text = "اكتب عنواناً صحيحاً يبدأ بـ https://";
            ServerError.Visibility = Visibility.Visible;
            return;
        }
        new DeviceStore().SaveServer(server);
        if (Environment.ProcessPath is { } exe) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        System.Windows.Application.Current.Shutdown();
    }
}
