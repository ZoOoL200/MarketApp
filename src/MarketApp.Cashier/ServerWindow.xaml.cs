using System.IO;
using System.Windows;

namespace MarketApp.Cashier;

public partial class ServerWindow : Window
{
    internal RegisterServer? Selection { get; private set; }

    internal ServerWindow(string address)
    {
        InitializeComponent();
        Address.Text = address;
        Loaded += (_, _) => { Address.Focus(); Address.SelectAll(); };
    }

    private void LocalClick(object sender, RoutedEventArgs e) => Address.Text = RegisterServer.Local.Address.AbsoluteUri;

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var selected = RegisterServer.Parse(Address.Text);
            selected.Save();
            Selection = selected;
            DialogResult = true;
        }
        catch (FormatException ex) { Error.Text = ex.Message; Address.Focus(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Error.Text = "تعذر حفظ الإعداد لحساب Windows الحالي."; }
    }
}
