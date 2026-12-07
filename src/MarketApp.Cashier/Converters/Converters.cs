using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace MarketApp.Cashier.Converters;

/// <summary>Visible when the value is "present": true, non-null, non-empty text, a number above zero. Invert flips it.</summary>
public sealed class VisibleWhen : IValueConverter
{
    public bool Invert { get; set; }
    public bool ZeroIsPresent { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool present = value switch
        {
            null => false,
            bool b => b,
            string s => s.Length > 0,
            int i => ZeroIsPresent ? i == 0 : i > 0,
            decimal d => d > 0,
            ICollection c => c.Count > 0,
            _ => true
        };
        return present != Invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>True when the bound value equals the parameter (enum name); used for radio buttons and segments.</summary>
public sealed class Equals : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal);
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Inverts a bool (for IsEnabled bindings).</summary>
public sealed class Not : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>True when the value is not null (and not empty text).</summary>
public sealed class IsNotNull : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is string s ? s.Length > 0 : value is not null;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}
