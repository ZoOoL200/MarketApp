using System.Globalization;
using System.Windows;
using MarketApp.Application.DTOs.Sales;

namespace MarketApp.Cashier;

public partial class AllocationWindow : Window
{
    private readonly List<SourceRow> rows;
    private readonly decimal requiredUnits;
    public IReadOnlyList<MainWindow.Portion> Parts { get; private set; } = [];

    public AllocationWindow(MainWindow.CartRow line, IReadOnlyList<CatalogLocationDto> locations, decimal[] balances)
    {
        InitializeComponent();
        requiredUnits = line.Units;
        Heading.Text = $"{line.Name} · الكمية المطلوبة {requiredUnits:0.00}";
        rows = locations.Select((location, i) => new SourceRow(location, balances[i],
            line.Parts.FirstOrDefault(p => p.LocationId == location.Id)?.Units ?? 0)).ToList();
        Locations.ItemsSource = rows;
    }

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        var parts = new List<MainWindow.Portion>();
        foreach (var row in rows)
        {
            if (!decimal.TryParse(MainWindow.NormalizeNumber(row.Input), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
                    out decimal units) || decimal.Round(units, 3) != units || units > row.Balance || units > requiredUnits)
            {
                Error.Text = $"أدخل كمية صحيحة ضمن رصيد {row.Name} والكمية المطلوبة.";
                return;
            }
            if (units > 0) parts.Add(new(row.Location.Id, row.Name, units));
        }
        if (!MatchesQuantity(parts, requiredUnits))
        {
            Error.Text = $"يجب أن يساوي مجموع الكميات {requiredUnits:0.00}.";
            return;
        }
        Parts = parts;
        DialogResult = true;
    }

    internal static bool MatchesQuantity(IEnumerable<MainWindow.Portion> parts, decimal required) =>
        parts.Sum(part => part.Units) == required;

    public sealed class SourceRow(CatalogLocationDto location, decimal balance, decimal units)
    {
        public CatalogLocationDto Location { get; } = location;
        public string Name => Location.Name;
        public decimal Balance { get; } = balance;
        public string BalanceLabel => $"الرصيد {Balance:0.00}";
        public string Input { get; set; } = units.ToString("0.00#");
    }
}
