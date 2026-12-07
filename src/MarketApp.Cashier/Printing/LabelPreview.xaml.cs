using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MarketApp.Cashier.Printing;

internal partial class LabelPreview : Window
{
    public int Copies { get; private set; }

    internal LabelPreview(ImageSource label, int initial, string printer)
    {
        InitializeComponent();
        Sample.Source = label;
        Printer.Text = printer;
        Amount.Text = initial.ToString(CultureInfo.InvariantCulture);
        Loaded += (_, _) => { Amount.Focus(); Amount.SelectAll(); };
    }

    internal static bool TryCopies(string text, out int count)
    {
        var digits = text.Trim().Select(c => c switch
        {
            >= '٠' and <= '٩' => (char)('0' + c - '٠'),
            >= '۰' and <= '۹' => (char)('0' + c - '۰'),
            _ => c
        });
        return int.TryParse(new string(digits.ToArray()), NumberStyles.None, CultureInfo.InvariantCulture,
            out count) && count is >= 1 and <= 999;
    }

    private void ValidateCount(object sender, TextChangedEventArgs e)
    {
        if (Send == null) return;
        Send.IsEnabled = TryCopies(Amount.Text, out _);
        Warning.Visibility = Send.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Adjust(int change)
    {
        int next = TryCopies(Amount.Text, out int current) ? Math.Clamp(current + change, 1, 999) : 1;
        Amount.Text = next.ToString(CultureInfo.InvariantCulture);
    }

    private void Decrease(object sender, RoutedEventArgs e) => Adjust(-1);
    private void Increase(object sender, RoutedEventArgs e) => Adjust(1);

    private void Accept(object sender, RoutedEventArgs e)
    {
        if (!TryCopies(Amount.Text, out int count)) return;
        Copies = count;
        DialogResult = true;
    }
}
