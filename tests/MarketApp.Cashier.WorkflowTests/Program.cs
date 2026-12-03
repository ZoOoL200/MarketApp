using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Authentication;
using MarketApp.Application.DTOs.Branches;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.Users;

namespace MarketApp.Cashier.WorkflowTests;

internal static class Program
{
    [STAThread]
    public static int Main()
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var directory = Directory.CreateTempSubdirectory("market-register-test-");
        var server = new RegisterServer(new Uri("https://register.test/"), directory.FullName);
        var wire = new TestRegister();
        var window = new MainWindow(new RegisterApi(server, wire));
        int exit = 1;
        window.ContentRendered += async (_, _) =>
        {
            try { await Exercise(window, wire); Console.WriteLine("PASS: register workflow"); exit = 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            finally { window.Close(); app.Shutdown(); }
        };
        try { app.Run(window); }
        finally { directory.Delete(true); }
        return exit;
    }

    private static async Task Exercise(MainWindow w, TestRegister wire)
    {
        void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
        void Enter(TextBox box) => box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(box)!, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });
        w.Username.Text = "test.seller";
        w.Password.Password = "fixture";
        Click(w.LoginAction);
        await Wait(() => w.Locations.Items.Count == 2 && w.Forms.IsEnabled);
        Click(w.OpenAction);
        await Wait(() => w.Search.IsVisible && w.Forms.IsEnabled);
        Require(!w.HistoryPane.IsVisible && !w.ReturnsNav.IsVisible, "Unexpected initial seller workspace");
        for (int i = 0; i < 2; i++) { w.Search.Text = "SKU-A"; Enter(w.Search); }
        Require(w.Basket.Items.Count == 1 && ((MainWindow.CartRow)w.Basket.Items[0]).Units == 2, "Repeat scan did not increment");
        Click(w.EditLine);
        w.Price.Text = "99"; Enter(w.Price);
        Require(w.EditorError.IsVisible && !w.Confirm.IsEnabled, "Below-floor edit accepted");
        w.Price.Text = "125"; Enter(w.Price);
        Require(w.Search.IsKeyboardFocused && decimal.Parse(w.Total.Text) == 250m, "Edit total or scan focus incorrect");
        Click(w.HistoryNav);
        await Wait(() => w.HistoryPane.IsVisible && w.Forms.IsEnabled);
        Click(w.SaleNav);
        Require(w.Search.IsKeyboardFocused && w.Basket.Items.Count == 1, "Draft or focus lost during navigation");
        Click(w.Confirm);
        await Wait(() => w.Forms.IsEnabled && w.Basket.Items.Count == 0);
        Require(wire.Posted is { Lines.Count: 2 } && wire.Posted.Lines.All(l => l.Quantity == 1 && l.SellingUnitPrice == 125m),
            "Expected one sale split across two stock locations");
        Require(w.Search.IsKeyboardFocused, "Scanner lost focus after checkout");
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    private static async Task Wait(Func<bool> ready)
    {
        var watch = Stopwatch.StartNew();
        while (!ready())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(8)) throw new TimeoutException("Register did not reach the expected state");
            await Task.Delay(20);
        }
    }
    private sealed class TestRegister : HttpMessageHandler
    {
        private readonly Guid branch = Guid.NewGuid(), seller = Guid.NewGuid(), product = Guid.NewGuid();
        private readonly Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        internal CreateSaleDto? Posted { get; private set; }
        private static PagedResult<T> Page<T>(params T[] items) => new(items, items.Length, 1, 100);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            object result;
            if (path == "/api/auth/login") result = new AuthResponseDto("Bearer","fixture",3600,"fixture",DateTime.UtcNow.AddHours(1));
            else if (path == "/api/auth/profile") result = new UserDetailsDto(seller,"test.seller","بائع الاختبار","",true,true,DateTime.UtcNow,["Seller"],[branch]);
            else if (path == "/api/branches") result = Page(new BranchDto(branch,"فرع الاختبار","B01",null,null,true));
            else if (path.EndsWith("/catalog/locations")) result = Page(new CatalogLocationDto(first,"المعرض","A"),new CatalogLocationDto(second,"المخزن","B"));
            else if (path.EndsWith("/catalog/stock")) result = Page(new CatalogStockDto(product,first,1),new CatalogStockDto(product,second,4));
            else if (path.EndsWith("/catalog")) result = Page(new CatalogProductDto(product,"صنف الاختبار","SKU-A",100m,1,[]));
            else if (path.EndsWith("/register-today")) result = Page<RegisterSaleDto>();
            else if (path.EndsWith("/sales") && request.Method == HttpMethod.Post)
            {
                Posted = await request.Content!.ReadFromJsonAsync<CreateSaleDto>(token);
                result = new SaleDto(Guid.NewGuid(),"B01-20261104-0001",Posted!.ClientSaleId,branch,first,seller,
                    DateTime.UtcNow,DateTime.UtcNow,null,250, [new SaleLineDto(Guid.NewGuid(),product,"صنف الاختبار","SKU-A",2,125,250)]);
            }
            else throw new InvalidOperationException("Unexpected register request " + path);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(result,result.GetType()) };
        }
    }
}
