using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Cashier.Core.Sales;

namespace MarketApp.Cashier.Core.ViewModels;

public enum StockFilter { All, Low, Out }

/// <summary>Branch stock: available, minimum price, incoming in open shipments; add to the invoice.</summary>
public sealed partial class InventoryViewModel : ScreenViewModel
{
    public const decimal LowStock = 5;

    public InventoryViewModel(ShellViewModel shell) : base(shell)
    {
        Filters = [new(StockFilter.All, "الكل") { IsSelected = true }, new(StockFilter.Low, "كمية قليلة"), new(StockFilter.Out, "نفدت")];
    }
    public override Screen Key => Screen.Inventory;
    public override string Title => "المخزون";
    public override string Glyph => Glyphs.Inventory;
    public override string FunctionKey => "F4";
    public override IReadOnlyList<KeyHint> Hints { get; } = [new("F2", "بحث"), new("↑↓", "اختيار"), new("F12", "أضف إلى الفاتورة")];

    public IReadOnlyList<FilterOption<StockFilter>> Filters { get; }
    public ObservableCollection<StockRow> Rows { get; } = [];
    private Dictionary<Guid, decimal> incoming = [];

    private string query = "";
    public string Query { get => query; set { if (SetProperty(ref query, value)) Apply(); } }

    private StockRow? selected;
    public StockRow? Selected { get => selected; set { if (SetProperty(ref selected, value)) OnPropertyChanged(nameof(InInvoice)); } }
    public string InInvoice => Selected is null ? "—" :
        Shell.Sale.Cart.Lines.FirstOrDefault(l => l.Product.Id == Selected.Product.Id) is { } l ? Fmt.Qty(l.Quantity) : "—";

    [RelayCommand]
    private void Filter(FilterOption<StockFilter> option) { foreach (var f in Filters) f.IsSelected = f == option; Apply(); }

    public override Task ActivateAsync() => RunAsync(async () =>
    {
        var ctx = Shell.Context;
        if (ctx.IsOnline)
        {
            await ctx.RefreshCatalogAsync();
            var shipments = await ctx.Api.PagesAsync<StockTransferDto>("api/stock-transfers");
            incoming = shipments.Where(t => t.DestinationLocationId == ctx.Store!.Id && t.Status == "InTransit")
                .SelectMany(t => t.Lines).GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        }
        Apply();
        Selected ??= Rows.FirstOrDefault();
    });

    private void Apply()
    {
        var products = Shell.Context.Catalog.Values.OrderBy(p => p.Name).ToList();
        string q = Query.Trim();
        var filter = Filters.First(f => f.IsSelected).Value;
        Filters[1].Label = $"كمية قليلة · {products.Count(p => p.Available > 0 && p.Available <= LowStock)}";
        Filters[2].Label = $"نفدت · {products.Count(p => p.Available <= 0)}";
        Rows.ReplaceWith(products
            .Where(p => q.Length == 0 || p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Sku.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Where(p => filter switch { StockFilter.Low => p.Available > 0 && p.Available <= LowStock, StockFilter.Out => p.Available <= 0, _ => true })
            .Select(p => new StockRow(p, incoming.GetValueOrDefault(p.Id))));
        if (Selected is not null) Selected = Rows.FirstOrDefault(r => r.Product.Id == Selected.Product.Id) ?? Rows.FirstOrDefault();
    }

    public override Task PrimaryAsync() => AddToInvoiceAsync();

    [RelayCommand]
    private async Task AddToInvoiceAsync()
    {
        if (Selected is null) return;
        if (!Selected.Product.CanSell) { Error = Selected.Product.Available <= 0 ? "الصنف نفد من الفرع" : "لا يوجد سعر معتمد لهذا الصنف"; return; }
        await Shell.GoAsync(Screen.Sale);
        Shell.Sale.Add(Selected.Product);
    }
}

public sealed record StockRow(SellableProduct Product, decimal Incoming)
{
    public string Name => Product.Name;
    public string Sku => Product.Sku;
    public string AvailableText => Fmt.Qty(Product.Available);
    public string MinimumText => Product.MinimumPrice is decimal m ? Fmt.Sdg(m) : "—";
    public string IncomingText => Incoming > 0 ? $"+ {Fmt.Qty(Incoming)}" : "—";
    public string IncomingDetail => Incoming > 0 ? $"{Fmt.Qty(Incoming)} في شحنة" : "—";
    public string Status => Product.Available <= 0 ? "نفد" : Product.Available <= InventoryViewModel.LowStock ? "كمية قليلة" : "متوفر";
    public Tone StatusTone => Product.Available <= 0 ? Tone.Error : Product.Available <= InventoryViewModel.LowStock ? Tone.Warning : Tone.Neutral;
    public bool HasBadge => StatusTone != Tone.Neutral;
}
