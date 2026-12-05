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

    private static IEnumerable<Button> Buttons(DependencyObject parent)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is Button button) yield return button;
            foreach (var descendant in Buttons(child)) yield return descendant;
        }
    }

    private static async Task Exercise(MainWindow w, TestRegister wire)
    {
        void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
        void Enter(TextBox box) => box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(box)!, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });
        Button ActionButton(FrameworkElement parent, string tag)
        {
            parent.UpdateLayout();
            return Buttons(parent).First(button => Equals(button.Tag, tag) && button.IsVisible);
        }
        var parts = new MainWindow.Portion[]
        {
            new(Guid.NewGuid(), "A", 1.5m), new(Guid.NewGuid(), "B", 1m)
        };
        Require(AllocationWindow.MatchesQuantity(parts, 2.5m) && !AllocationWindow.MatchesQuantity(parts, 2m),
            "Allocation must include fractional quantities");
        var labelSize = new Size(188, 110);
        var label = SkuLabel.CreateLabel("OF-101", labelSize);
        Require(label.Bounds.Width <= labelSize.Width && label.Bounds.Height <= labelSize.Height,
            "Barcode label overflows the printable area");
        Require(label.Children[1] is System.Windows.Media.ImageDrawing logo &&
            logo.Bounds.Bottom < label.Children[2].Bounds.Top, "Logo overlaps the barcode");
        var labels = new SkuLabel.Pages(label, new Rect(labelSize), labelSize, 3);
        Require(labels.PageCount == 3 && labels.GetPage(2).Visual != null &&
            labels.GetPage(3) == System.Windows.Documents.DocumentPage.Missing, "Label count mismatch");
        Require(LabelPreview.TryCopies("٣", out int count) && count == 3 &&
            !LabelPreview.TryCopies("0", out _) && !LabelPreview.TryCopies("1.5", out _) &&
            !LabelPreview.TryCopies("1000", out _), "Invalid label copy count");
        w.Username.Text = "test.seller";
        w.Password.Password = "fixture";
        Click(w.LoginAction);
        await Wait(() => w.Locations.Items.Count == 2 && w.Forms.IsEnabled);
        Click(w.OpenAction);
        await Wait(() => w.Search.IsVisible && w.Forms.IsEnabled);
        Require(!w.HistoryPane.IsVisible && !w.ReturnsNav.IsVisible, "Unexpected initial seller workspace");
        Require(!w.BranchNav.IsVisible && w.Categories.Items.Count == 3, "Unexpected manager access or filters");
        w.ProductQuery.Text = "SKU-A";
        Require(w.Products.Items.Count == 1, "Automatic product search failed");
        Click(w.ClearQuery);
        Require(w.ProductQuery.Text == "" && w.Search.IsKeyboardFocused, "Clear did not restore barcode focus");
        w.Categories.SelectedItem = "قطع";
        Require(w.Products.Items.Count == 1, "Product category filter failed");
        Click(ActionButton(w.Products, "AddProduct"));
        Require(w.Basket.Items.Count == 1 && w.Search.IsKeyboardFocused, "Tile did not add and refocus");
        Click(ActionButton(w.Basket, "Remove"));
        Require(w.Basket.Items.Count == 0, "Remove button left a line");
        w.Categories.SelectedItem = "زيوت";
        for (int i = 0; i < 2; i++) { w.Search.Text = "SKU-A"; Enter(w.Search); }
        Require(w.Basket.Items.Count == 1 && ((MainWindow.CartRow)w.Basket.Items[0]).Units == 2, "Repeat scan did not increment");
        Require(ActionButton(w.Basket, "Minus").IsEnabled, "Line tools missing after scan");
        Click(ActionButton(w.Basket, "Minus"));
        Require(!ActionButton(w.Basket, "Minus").IsEnabled && decimal.Parse(w.Total.Text) == 100m, "Minimum quantity guard failed");
        Click(ActionButton(w.Basket, "Plus"));
        Require(w.Search.IsKeyboardFocused && decimal.Parse(w.Total.Text) == 200m, "Quick increment or focus failed");
        Click(ActionButton(w.Basket, "Edit"));
        w.Price.Text = "99"; Enter(w.Price);
        Require(w.EditorError.IsVisible && !w.Confirm.IsEnabled, "Below-floor edit accepted");
        w.Price.Text = "125"; Enter(w.Price);
        Require(w.Search.IsKeyboardFocused && decimal.Parse(w.Total.Text) == 250m, "Edit total or scan focus incorrect");
        Click(ActionButton(w.Basket, "Plus"));
        Require(decimal.Parse(w.Total.Text) == 375m, "New quantity lost the agreed unit price");
        Click(ActionButton(w.Basket, "Minus"));
        Click(ActionButton(w.Basket, "Edit"));
        w.Quantity.Text = "٢٫٥"; Enter(w.Quantity);
        Require(decimal.Parse(w.Total.Text) == 312.5m, "Fractional quantity lost");
        Require(((MainWindow.CartRow)w.Basket.Items[0]).QuantityPrice.StartsWith(2.5m.ToString("0.00")),
            "Cart quantity must display two decimals");
        Click(ActionButton(w.Basket, "Edit"));
        w.Quantity.Text = "2"; Enter(w.Quantity);
        Click(w.HoldDraft);
        Require(w.Basket.Items.Count == 0 && !w.Confirm.IsEnabled && wire.Posted == null,
            "Hold must not submit or debit the sale");
        w.Search.Text = "SKU-A";
        Enter(w.Search);
        Require(!w.HoldDraft.IsEnabled && decimal.Parse(w.Total.Text) == 100m,
            "The next cart must be independent and cannot overwrite a held draft");
        Click(ActionButton(w.Basket, "Remove"));
        Click(w.HoldDraft);
        Require(w.Basket.Items.Count == 1 && decimal.Parse(w.Total.Text) == 250m && w.Search.IsKeyboardFocused,
            "Restoring the held cart must preserve negotiated prices and scanner focus");
        Click(w.HistoryNav);
        await Wait(() => w.HistoryPane.IsVisible && w.Forms.IsEnabled);
        Require(w.RegisterSummary.Text.Contains(125m.ToString("N2")) && w.TodaySales.Items.Count == 1,
            "Daily posted amount missing");
        w.ReceiptSearch.Text = "missing";
        Require(w.TodaySales.Items.Count == 0, "Receipt filter did not update on input");
        w.ReceiptSearch.Text = "b01";
        Require(w.TodaySales.Items.Count == 1, "Partial receipt match failed");
        w.ReceiptSearch.Clear();
        Require(w.TodaySales.Items.Count == 1, "Clearing the receipt filter did not restore the register");
        Click(w.QueueNav);
        Require(w.EmptyRegister.IsVisible && w.TodaySales.Items.Count == 0, "Queue shows posted invoices");
        Click(w.SaleNav);
        Require(w.Search.IsKeyboardFocused && w.Basket.Items.Count == 1, "Draft or focus lost during navigation");
        Click(w.LabelsNav);
        w.LabelQuery.Text = "SKU-A";
        Require(w.LabelsPane.IsVisible && w.LabelRows.Items.Count == 1, "SKU label search failed");
        w.LabelQuery.Text = "not-found";
        Require(w.LabelsEmpty.IsVisible && w.Basket.Items.Count == 1, "Label search affected sale");
        Click(w.SaleNav);
        Click(w.Confirm);
        Require(w.ReviewOverlay.IsVisible && wire.Posted == null, "Sale posted before confirmation");
        Click(w.CancelReview);
        Require(w.Search.IsKeyboardFocused && w.Basket.Items.Count == 1 && wire.Posted == null,
            "Review cancellation must keep the cart");
        Click(w.Confirm);
        Click(w.PostSale);
        await Wait(() => w.Forms.IsEnabled && w.Basket.Items.Count == 0);
        Require(wire.Posted is { Lines.Count: 2 } && wire.Posted.Lines.All(l => l.Quantity == 1 && l.SellingUnitPrice == 125m),
            "Expected one sale split across two stock locations");
        Require(w.Search.IsKeyboardFocused && w.Search.Text.Length == 0 && !w.ReviewOverlay.IsVisible && !w.LineEditor.IsVisible,
            "Scanner or cart not reset after checkout");
        Click(w.Logout);
        await Wait(() => w.LoginPanel.IsVisible && w.Forms.IsEnabled);
        wire.Manager = true;
        w.Username.Text = "test.manager";
        w.Password.Password = "fixture";
        Click(w.LoginAction);
        await Wait(() => w.ScopePanel.IsVisible && w.Forms.IsEnabled);
        Click(w.OpenAction);
        await Wait(() => w.CheckoutPane.IsVisible && w.Forms.IsEnabled);
        Require(w.BranchNav.IsVisible && w.ReturnsNav.IsVisible, "Manager workspaces missing");
        Click(w.BranchNav);
        Require(w.BranchHome.IsVisible && !w.BranchPane.IsVisible, "Expected manager home");
        Click(ActionButton(w.BranchTools, "Stock"));
        await Wait(() => w.BranchPane.IsVisible && w.Forms.IsEnabled);
        Require(w.TaskRows.Items.Count == 2 && !w.BranchHome.IsVisible, "Stock task not loaded");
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
        internal bool Manager { get; set; }
        internal CreateSaleDto? Posted { get; private set; }
        private static PagedResult<T> Page<T>(params T[] items) => new(items, items.Length, 1, 100);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            object result;
            if (path == "/api/auth/login") result = new AuthResponseDto("Bearer","fixture",3600,"fixture",DateTime.UtcNow.AddHours(1));
            else if (path == "/api/auth/profile") result = new UserDetailsDto(seller,"test.seller","بائع الاختبار","",true,true,DateTime.UtcNow,[Manager ? "BranchManager" : "Seller"],[branch]);
            else if (path == "/api/auth/logout") return new HttpResponseMessage(HttpStatusCode.NoContent);
            else if (path == "/api/branches") result = Page(new BranchDto(branch,"فرع الاختبار","B01",null,null,true));
            else if (path == "/api/branch-requests/policy") result = new RegisterPolicyDto(24);
            else if (path.EndsWith("/catalog/locations")) result = Page(new CatalogLocationDto(first,"المعرض","A"),new CatalogLocationDto(second,"المخزن","B"));
            else if (path.EndsWith("/catalog/stock")) result = Page(new CatalogStockDto(product,first,1),new CatalogStockDto(product,second,4));
            else if (path.EndsWith("/catalog")) result = Page(
                new CatalogProductDto(product,"صنف الاختبار","SKU-A",100m,1,[]) { CategoryName = "قطع" },
                new CatalogProductDto(Guid.NewGuid(),"زيت","SKU-B",80m,1,[]) { CategoryName = "زيوت" });
            else if (path.EndsWith("/register-today")) result = Page(new RegisterSaleDto("B01-0001", DateTime.UtcNow, 125m, false));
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
