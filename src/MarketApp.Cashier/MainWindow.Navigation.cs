using System.Windows;
using System.Windows.Controls;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Sales;

namespace MarketApp.Cashier;

public partial class MainWindow
{
    private int returnsPage = 1;
    private bool CanReadReturns => seller?.Roles.Any(r => r is "BranchManager" or "FinanceManager") == true;

    private void SelectWorkspace(RadioButton destination)
    {
        destination.IsChecked = true;
        showQueue = destination == QueueNav;
        CheckoutPane.Visibility = destination == SaleNav ? Visibility.Visible : Visibility.Collapsed;
        HistoryPane.Visibility = destination == HistoryNav || showQueue ? Visibility.Visible : Visibility.Collapsed;
        ReturnsPane.Visibility = destination == ReturnsNav ? Visibility.Visible : Visibility.Collapsed;
        DisplayRegister();
    }

    private async void NavigateClick(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton destination || busy) return;
        SelectWorkspace(destination);
        if (destination == SaleNav) { Status.Text = ""; FocusScanner(); }
        else if (destination == ReturnsNav) await RunAsync(() => ReadReturns(1));
        else if (destination == HistoryNav && !offline) await ChangeRegisterDay(historyDay);
        else Status.Text = offline && destination == HistoryNav ? "دون اتصال · يعرض السجل الفواتير المتاحة على الجهاز." : "";
    }

    private async void ReturnPageClick(object sender, RoutedEventArgs e) =>
        await RunAsync(() => ReadReturns(sender == NextReturns ? returnsPage + 1 : returnsPage - 1));

    private async Task ReadReturns(int page)
    {
        ReturnsGrid.ItemsSource = null;
        PreviousReturns.IsEnabled = NextReturns.IsEnabled = false;
        if (!CanReadReturns) return;
        var result = await api.GetAsync<PagedResult<ReturnDto>>($"{SalesPath}/sales-returns?PageNumber={page}&PageSize=25");
        ReturnsGrid.ItemsSource = result.Items.Select(r => new
        {
            r.Number, Date = LocalTime(r.CreatedAtUtc).ToString("yyyy-MM-dd HH:mm"), r.Refund
        }).ToList();
        returnsPage = result.PageNumber;
        PreviousReturns.IsEnabled = result.HasPreviousPage;
        NextReturns.IsEnabled = result.HasNextPage;
        Status.Text = result.TotalCount == 0 ? "لا توجد مرتجعات مسجلة لهذا الفرع." : $"الصفحة {returnsPage} من {result.TotalPages}";
    }
}
