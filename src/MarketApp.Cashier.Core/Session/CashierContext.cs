using System.Net;
using MarketApp.Application.Common.Security;
using System.Text.Json;
using MarketApp.Application.DTOs.Branches;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.Users;
using MarketApp.Cashier.Core.Api;
using MarketApp.Cashier.Core.Device;
using MarketApp.Cashier.Core.Offline;
using MarketApp.Cashier.Core.Sales;

namespace MarketApp.Cashier.Core.Session;

public sealed record SignedInUser(Guid Id, string Name, bool IsManager)
{
    public string Initial => string.IsNullOrEmpty(Name) ? "؟" : Name[..1];
    public string RoleLabel => IsManager ? "مدير" : "كاشير";
}

public enum Connection { Online, Offline, EndingSoon, Blocked }

/// <summary>
/// Everything one open register knows: who is signed in, the branch and its single store, the catalog
/// (kept on disk for offline selling), the offline outbox and the 24h selling window.
/// </summary>
public sealed class CashierContext : IDisposable
{
    
    private readonly DeviceStore device;
    private Dictionary<Guid, SellableProduct> catalog = [];

    public CashierContext(DeviceStore device, CashierApiClient api, Func<DateTime>? utcNow = null, Func<long>? tickNow = null)
    {
        this.device = device;
        Api = api;
        UtcNow = utcNow ?? (() => DateTime.UtcNow);
        DataFolder = device.DataFolder(api.Address);
        Outbox = new SaleOutbox(DataFolder);
        Numbers = new OfflineNumbers(DataFolder);
        Window = new SellingWindow(Path.Combine(DataFolder, "heartbeat.json"), UtcNow, tickNow);
        RegisterId = device.RegisterId();
        Photos = new PhotoCache(DataFolder, (p, ct) => Api.PhotoAsync(p.Id, p.PhotoId!.Value, ct));
    }

    public CashierApiClient Api { get; }
    public Func<DateTime> UtcNow { get; }
    public string DataFolder { get; }
    public SaleOutbox Outbox { get; }
    public OfflineNumbers Numbers { get; }
    public SellingWindow Window { get; }
    /// <summary>Product photos saved on this PC (downloaded in the background after each catalog refresh).</summary>
    public PhotoCache Photos { get; }
    public Guid RegisterId { get; }
    public string RegisterName { get; set; } = Environment.MachineName;
    public SignedInUser? User { get; private set; }
    public BranchDto? Branch { get; private set; }
    public CatalogLocationDto? Store { get; private set; }
    public IReadOnlyDictionary<Guid, SellableProduct> Catalog => catalog;
    public DateTime? CatalogLoadedAtUtc { get; private set; }
    public DateTime? LastSyncUtc { get; private set; }
    public bool IsOnline { get; private set; }

    /// <summary>Sign in with the API and open the first active branch this account is assigned to.</summary>
    public async Task SignInAsync(string userName, string password, CancellationToken ct = default)
    {
        await Api.LoginAsync(userName, password, ct);
        var profile = await Api.GetAsync<UserDetailsDto>("api/auth/profile", ct);
        bool manager = profile.Roles.Contains(AppRoles.BranchManager);
        if (!manager && !profile.Roles.Contains(AppRoles.Seller))
        {
            await Api.LogoutAsync();
            throw new InvalidOperationException("هذا الحساب ليس حساب بيع. استخدم لوحة التحكم على الويب.");
        }
        var branches = await Api.PagesAsync<BranchDto>("api/branches?IsActive=true", ct);
        var branch = branches.FirstOrDefault(b => profile.BranchIds.Contains(b.Id)) ?? branches.FirstOrDefault()
            ?? throw new InvalidOperationException("لا يوجد فرع نشط مرتبط بهذا الحساب.");
        var stores = await Api.PagesAsync<CatalogLocationDto>($"api/branches/{branch.Id}/catalog/locations", ct);
        User = new SignedInUser(profile.Id, string.IsNullOrWhiteSpace(profile.FullName) ? profile.UserName : profile.FullName, manager);
        Branch = branch;
        Store = stores.FirstOrDefault() ?? throw new InvalidOperationException("لا يوجد مخزن لهذا الفرع.");
        IsOnline = true;
        LoadCachedCatalog();
        await RefreshCatalogAsync(ct);
    }

    public async Task SignOutAsync()
    {
        await Api.LogoutAsync();
        User = null;
    }

    private string CatalogFile => Path.Combine(DataFolder, "Catalog", $"{Branch!.Id:N}.json");

    /// <summary>Prices, minimums and stock of the branch store; saved for offline selling.</summary>
    public async Task RefreshCatalogAsync(CancellationToken ct = default)
    {
        var products = await Api.PagesAsync<CatalogProductDto>($"api/branches/{Branch!.Id}/catalog", ct);
        var stock = await Api.PagesAsync<CatalogStockDto>($"api/branches/{Branch.Id}/catalog/stock?locationId={Store!.Id}", ct);
        var onHand = stock.Where(s => s.InventoryLocationId == Store.Id).GroupBy(s => s.ProductId).ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity));
        catalog = products.ToDictionary(p => p.Id, p => SellableProduct.From(p, onHand.GetValueOrDefault(p.Id)));
        CatalogLoadedAtUtc = UtcNow();
        Directory.CreateDirectory(Path.GetDirectoryName(CatalogFile)!);
        File.WriteAllBytes(CatalogFile + ".tmp", JsonSerializer.SerializeToUtf8Bytes(new CachedCatalog(CatalogLoadedAtUtc.Value, catalog.Values.ToList())));
        File.Move(CatalogFile + ".tmp", CatalogFile, overwrite: true);
        var snapshot = catalog.Values.ToList();
        _ = Task.Run(() => Photos.SyncAsync(snapshot));
    }

    private void LoadCachedCatalog()
    {
        try
        {
            var cached = JsonSerializer.Deserialize<CachedCatalog>(File.ReadAllBytes(CatalogFile));
            if (cached is null) return;
            catalog = cached.Products.ToDictionary(p => p.Id);
            CatalogLoadedAtUtc = cached.LoadedAtUtc;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
    }

    /// <summary>Stock goes down locally after a sale so the next line check is right before the next refresh.</summary>
    public void TakeFromStock(IEnumerable<(Guid ProductId, decimal Quantity)> lines)
    {
        foreach (var (id, qty) in lines)
            if (catalog.TryGetValue(id, out var p)) catalog[id] = p with { Available = Math.Max(0, p.Available - qty) };
    }

    public Connection ConnectionState() => IsOnline ? Connection.Online : Window.State() switch
    {
        OfflineState.Allowed => Connection.Offline,
        OfflineState.EndingSoon => Connection.EndingSoon,
        _ => Connection.Blocked
    };

    public bool CanSell => ConnectionState() != Connection.Blocked;

    /// <summary>Heartbeat; on success the register is online and the 24h window restarts.</summary>
    public async Task<bool> HeartbeatAsync(string? appVersion, CancellationToken ct = default)
    {
        if (Branch is null || !Api.SignedIn) return false;
        var branchId = Branch.Id;
        try
        {
            var result = await Api.PostAsync<RegisterHeartbeatResultDto>($"api/branches/{Branch.Id}/registers/heartbeat", new RegisterHeartbeatDto
            {
                RegisterId = RegisterId, Name = RegisterName.Length > 100 ? RegisterName[..100] : RegisterName,
                AppVersion = appVersion, PendingSales = Outbox.Count(Branch.Id)
            }, ct);
            Window.Record(result);
            Numbers.SetCode(branchId, result.RegisterCode);
            IsOnline = true;
            return true;
        }
        catch (HttpRequestException e) when (e.StatusCode is null or >= HttpStatusCode.InternalServerError) { IsOnline = false; }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { IsOnline = false; }
        return false;
    }

    public void MarkOffline() => IsOnline = false;

    /// <summary>Sends queued offline sales, oldest first. Returns (sent, held for review). Stops at the first network failure.</summary>
    public async Task<(int Sent, int Held, string? Error)> SyncOutboxAsync(CancellationToken ct = default)
    {
        if (Branch is null) return (0, 0, null);
        int sent = 0, held = 0;
        foreach (var sale in Outbox.Read(Branch.Id))
        {
            try
            {
                var (status, body) = await Api.PostWithStatusAsync<JsonElement>($"api/branches/{Branch.Id}/sales/sync", sale.Submission, ct);
                if (status == HttpStatusCode.Accepted) held++; else sent++;
                Outbox.Acknowledge(sale);
                if (status != HttpStatusCode.Accepted && PostedNumber(body) is { } number && number != sale.Receipt.Number) SaleSynced?.Invoke(sale.Receipt.Number, number);
            }
            catch (HttpRequestException e) when (e.StatusCode is null or >= HttpStatusCode.InternalServerError)
            {
                IsOnline = false;
                return (sent, held, "تعذر الاتصال بالخادم");
            }
            catch (HttpRequestException e) { return (sent, held, e.Message); }
        }
        if (sent + held > 0 || IsOnline) LastSyncUtc = UtcNow();
        return (sent, held, null);
    }

    /// <summary>Raised when an offline sale gets its branch number from the server (local reference, new number).</summary>
    public event Action<string, string>? SaleSynced;

    private static string? PostedNumber(JsonElement body) =>
        body.ValueKind == JsonValueKind.Object && (body.TryGetProperty("number", out var n) || body.TryGetProperty("Number", out n)) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;

    public void Dispose() => Api.Dispose();

    private sealed record CachedCatalog(DateTime LoadedAtUtc, List<SellableProduct> Products);
}
