using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MarketApp.Cashier;

public partial class MainWindow
{
    // One draft per open register session. Holding it does not reserve stock.
    private readonly List<CartRow> heldDraft = [];

    private void HoldDraftClick(object sender, RoutedEventArgs e)
    {
        if (busy || pending != null || draftChanged || ReviewOverlay.IsVisible) return;
        if (heldDraft.Count == 0 && rows.Count > 0)
        {
            heldDraft.AddRange(rows);
            rows.Clear();
            Status.Text = "عُلّقت الفاتورة لهذه الجلسة. الكميات غير محجوزة.";
        }
        else if (rows.Count == 0 && heldDraft.Count > 0)
        {
            foreach (var row in heldDraft) rows.Add(row);
            heldDraft.Clear();
            Status.Text = "استُعيدت المسودة. راجع الإجمالي قبل البيع.";
        }
        else return;
        FinishEditing();
        UpdateBasket();
        AnimateEntry(Basket);
    }

    private void VoidDraftClick(object sender, RoutedEventArgs e)
    {
        if (busy || pending != null || draftChanged || ReviewOverlay.IsVisible || rows.Count == 0) return;
        if (MessageBox.Show(this, "هل تريد إزالة جميع الأصناف من الفاتورة الحالية؟",
            "إلغاء المسودة", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) == MessageBoxResult.Yes)
        {
            rows.Clear();
            FinishEditing();
            UpdateBasket();
            Status.Text = "أُلغيت المسودة.";
        }
        FocusScanner();
    }

    private bool LineIsCurrent(CartRow row)
    {
        var product = catalog.FirstOrDefault(p => p.Id == row.Id);
        if (product == null || product.Data.PriceRevision != row.Revision ||
            product.Data.MinimumSellingPrice is not decimal floor || row.UnitPrice < floor) return false;
        foreach (var part in row.Parts)
        {
            int index = sources.FindIndex(s => s.Id == part.LocationId);
            if (index < 0 || product.Balances[index] < part.Units) return false;
        }
        return true;
    }

    private void QueryChanged(object sender, TextChangedEventArgs e)
    {
        if (Search == null || Categories == null) return;
        if (ProductQuery.Text.Length > 0 && Search.Text.Length > 0)
        {
            Search.Clear();
            return;
        }
        SearchChanged(sender, e);
    }

    private void TileEnter(object sender, System.Windows.Input.MouseEventArgs e) =>
        LiftTile((Border)sender, -2);

    private void TileLeave(object sender, System.Windows.Input.MouseEventArgs e) =>
        LiftTile((Border)sender, 0);

    private static void LiftTile(Border tile, double height)
    {
        if (tile.RenderTransform is not TranslateTransform offset)
        {
            offset = new TranslateTransform();
            tile.RenderTransform = offset;
        }
        if (!SystemParameters.ClientAreaAnimation)
        {
            offset.BeginAnimation(TranslateTransform.YProperty, null);
            offset.Y = 0;
            return;
        }
        offset.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(height, TimeSpan.FromMilliseconds(95)));
    }

    private static void AnimateEntry(FrameworkElement target)
    {
        if (!SystemParameters.ClientAreaAnimation || !target.IsVisible) return;
        var offset = new TranslateTransform();
        target.RenderTransform = offset;
        var duration = new Duration(TimeSpan.FromMilliseconds(145));
        var slide = new DoubleAnimation(6, 0, duration)
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        offset.BeginAnimation(TranslateTransform.YProperty, slide);
        target.BeginAnimation(OpacityProperty, new DoubleAnimation(0.72, 1, duration)
        {
            FillBehavior = FillBehavior.Stop
        });
    }

    private void RevealLine(CartRow row)
    {
        Basket.ScrollIntoView(row);
        Dispatcher.InvokeAsync(() =>
        {
            if (Basket.SelectedItem == row &&
                Basket.ItemContainerGenerator.ContainerFromItem(row) is ListBoxItem item)
                AnimateEntry(item);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }
}
