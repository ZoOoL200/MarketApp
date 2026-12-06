using System.Windows;
using System.Windows.Controls;

namespace MarketApp.Cashier;

public partial class MainWindow
{
    private bool updatingCategories;

    private static bool Matches(ProductChoice item, string term) =>
        item.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
        item.Data.Sku.Contains(term, StringComparison.OrdinalIgnoreCase);

    private void RebuildCategories()
    {
        var previous = Categories.SelectedIndex > 0 ? Categories.SelectedItem as string : null;
        var names = catalog.Select(p => p.Data.CategoryName)
            .OfType<string>().Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct().OrderBy(name => name, StringComparer.CurrentCulture).ToList();
        int restore = previous == null ? 0 : names.IndexOf(previous) + 1;
        names.Insert(0, "الكل");
        updatingCategories = true;
        Categories.ItemsSource = names;
        Categories.SelectedIndex = restore;
        Categories.Visibility = VisibleWhen(names.Count > 1);
        updatingCategories = false;
        FilterProducts();
    }

    private void CategoryChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updatingCategories || Categories.SelectedIndex < 0) return;
        if (Categories.SelectedIndex > 0 && Search.Text.Length > 0)
            Search.Clear();
        else if (Categories.SelectedIndex > 0 && ProductQuery.Text.Length > 0)
            ProductQuery.Clear();
        else
            FilterProducts();
        AnimateEntry(Products);
        if (!Search.IsKeyboardFocused && !ProductQuery.IsKeyboardFocused) FocusScanner();
    }

    private void CatalogResized(object sender, SizeChangedEventArgs e)
    {
        // Reserve space for the vertical scrollbar even with a single row.
        double width = Math.Max(1, e.NewSize.Width - SystemParameters.VerticalScrollBarWidth - 10);
        int columns = Math.Clamp((int)(width / 145), 1, 7);
        Products.Tag = Math.Floor(width / columns);
    }

    private void TileClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ProductChoice product }) AddOne(product);
    }

    private void FinishEditing()
    {
        LineEditor.Visibility = Visibility.Collapsed;
        Products.SelectedItem = null;
        Search.Clear();
        ProductQuery.Clear();
        FocusScanner();
    }

    private void LabelQueryChanged(object sender, TextChangedEventArgs e)
    {
        if (LabelRows != null) RefreshLabels();
    }

    private void RefreshLabels()
    {
        string term = LabelQuery.Text.Trim();
        var results = catalog.Where(item => Matches(item, term)).ToList();
        LabelRows.ItemsSource = results;
        LabelsEmpty.Visibility = VisibleWhen(results.Count == 0);
    }

    private void PrintProduct(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ProductChoice product }) PrintFor(product);
    }

    private void BranchGridChanged(object sender, SizeChangedEventArgs e)
    {
        BranchTools.Columns = Math.Clamp((int)(e.NewSize.Width / 274), 1, 3);
    }

    private void BranchBack(object sender, RoutedEventArgs e)
    {
        if (busy || !IsManager) return;
        SelectWorkspace(BranchNav);
        Status.Text = "";
        BranchTools.Children.OfType<Button>().FirstOrDefault(button => Equals(button.Tag, task))?.Focus();
    }

    private bool ValidateDraft()
    {
        var outdated = rows.FirstOrDefault(row => !LineIsCurrent(row));
        if (outdated == null) return true;
        Basket.SelectedItem = outdated;
        RevealLine(outdated);
        Status.Text = $"تغيّر سعر أو رصيد «{outdated.Name}». عدّل الصنف أو أزله قبل إتمام البيع.";
        return false;
    }

    private void ReviewClick(object sender, RoutedEventArgs e)
    {
        if (busy || !Confirm.IsEnabled || !CheckoutPane.IsVisible || ReviewOverlay.IsVisible) return;
        if (pending != null)
        {
            ConfirmClick(sender, e);
            return;
        }
        if (!ValidateDraft()) return;
        ReviewNote.Text = offline ? "سيُحفظ البيع على الجهاز لحين المزامنة." : $"سيُسجّل البيع في {branch?.Name}.";
        PostSale.Content = offline ? "حفظ البيع محليًا" : "تأكيد البيع";
        ReviewOverlay.Visibility = Visibility.Visible;
        SalePanel.IsEnabled = Logout.IsEnabled = false;
        AnimateEntry(ReviewCard);
        CancelReview.Focus();
    }

    private void CloseReview()
    {
        ReviewOverlay.Visibility = Visibility.Collapsed;
        SalePanel.IsEnabled = Logout.IsEnabled = true;
        FocusScanner();
    }

    private void CancelReviewClick(object sender, RoutedEventArgs e) => CloseReview();

    private void PostSaleClick(object sender, RoutedEventArgs e)
    {
        if (busy || !ReviewOverlay.IsVisible) return;
        CloseReview();
        if (Confirm.IsEnabled) ConfirmClick(sender, e);
    }
}
