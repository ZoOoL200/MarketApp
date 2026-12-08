using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MarketApp.Cashier.Converters;

/// <summary>Amount and quantity boxes take digits (Latin or Arabic), "," and "." only; letters typed or pasted are dropped.</summary>
public static class NumericInput
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(NumericInput), new PropertyMetadata(false, OnChanged));

    public static bool GetIsEnabled(DependencyObject o) => (bool)o.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject o, bool value) => o.SetValue(IsEnabledProperty, value);

    public static bool IsAllowed(string text) => text.All(c => char.IsDigit(c) || c is ',' or '.' or '٫' or '٬');

    private static void OnChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not TextBox box) return;
        if (e.NewValue is true)
        {
            box.PreviewTextInput += OnText;
            DataObject.AddPastingHandler(box, OnPaste);
        }
        else
        {
            box.PreviewTextInput -= OnText;
            DataObject.RemovePastingHandler(box, OnPaste);
        }
    }

    private static void OnText(object sender, TextCompositionEventArgs e) { if (!IsAllowed(e.Text)) e.Handled = true; }

    private static void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetData(DataFormats.UnicodeText) is not string text || !IsAllowed(text.Trim())) e.CancelCommand();
    }
}
