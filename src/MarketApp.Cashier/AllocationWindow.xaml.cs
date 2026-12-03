using System.Globalization;
using System.Windows;
using MarketApp.Application.DTOs.Sales;

namespace MarketApp.Cashier;

public partial class AllocationWindow : Window
{
    private readonly List<SourceRow> rows;
    private readonly int requiredUnits;
    public IReadOnlyList<MainWindow.Portion> Parts { get; private set; } = [];

    public AllocationWindow(MainWindow.CartRow line, IReadOnlyList<CatalogLocationDto> locations, decimal[] balances)
    {
        InitializeComponent();
        requiredUnits = line.Units;
        Heading.Text = $"{line.Name} · الكمية المطلوبة {requiredUnits}";
        rows = locations.Select((location, i) => new SourceRow(location, balances[i],
            line.Parts.FirstOrDefault(p => p.LocationId == location.Id)?.Units ?? 0)).ToList();
        Locations.ItemsSource = rows;
    }

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        var parts = new List<MainWindow.Portion>();
        foreach (var row in rows)
        {
            if (!int.TryParse(MainWindow.NormalizeNumber(row.Input), NumberStyles.None, CultureInfo.InvariantCulture,
                    out int units) || units > row.Balance || units > requiredUnits)
            {
                Error.Text = $"أدخل كمية صحيحة ضمن رصيد {row.Name} والكمية المطلوبة.";
                return;
            }
            if (units > 0) parts.Add(new(row.Location.Id, row.Name, units));
        }
        if (parts.Sum(p => (long)p.Units) != requiredUnits)
        {
            Error.Text = $"يجب أن يساوي مجموع الكميات {requiredUnits}.";
            return;
        }
        Parts = parts;
        DialogResult = true;
    }

    public sealed class SourceRow(CatalogLocationDto location, decimal balance, int units)
    {
        public CatalogLocationDto Location { get; } = location;
        public string Name => Location.Name;
        public decimal Balance { get; } = balance;
        public string BalanceLabel => $"الرصيد {Balance:0.###}";
        public string Input { get; set; } = units.ToString();
    }
}
