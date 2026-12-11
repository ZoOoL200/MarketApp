using System.Windows.Controls;
using System.Windows.Input;

namespace MarketApp.Cashier.Views;

/// <summary>Search box + list: ↑↓ move the selected row without leaving the box.</summary>
internal static class ViewKeys
{
    public static bool MoveSelection(ListBox list, KeyEventArgs e)
    {
        int delta = e.Key switch { Key.Down => 1, Key.Up => -1, _ => 0 };
        if (delta == 0 || list.Items.Count == 0) return false;
        list.SelectedIndex = Math.Clamp(list.SelectedIndex + delta, 0, list.Items.Count - 1);
        list.ScrollIntoView(list.SelectedItem);
        e.Handled = true;
        return true;
    }
}
