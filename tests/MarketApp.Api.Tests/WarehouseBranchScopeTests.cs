using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Application.DTOs.Products;
using MarketApp.Application.DTOs.InventoryLocations;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.Stock;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Domain.Entity.Main;
using MarketApp.Domain.Enums;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;
public sealed partial class SalesApiTests
{
    private async Task<(Guid Central, Guid Other, Guid Same)> ScopeLocations()
    {
        await using var db=NewDb();var c=new InventoryLocation{Name="Central",Code="CW"};var o=new InventoryLocation{Name="Other",Code="OB",BranchId=_otherBranch};var s=new InventoryLocation{Name="Branch warehouse",Code="BW",BranchId=_branch};db.InventoryLocations.AddRange(c,o,s);await db.SaveChangesAsync();return(c.Id,o.Id,s.Id);
    }
    private CreateStockTransferDto TransferRequest(Guid source,Guid destination,decimal quantity=2)=>new(){SourceLocationId=source,DestinationLocationId=destination,Lines=[new(){ProductId=_product,Quantity=quantity,BaselineUnitPrice=100}]};
    private async Task<StockTransferDto> CreateTransfer(Guid source,Guid destination,decimal quantity=2)
    {
        var r=await _client.PostAsJsonAsync("/api/stock-transfers",TransferRequest(source,destination,quantity));Assert.True(r.IsSuccessStatusCode,await r.Content.ReadAsStringAsync());return(await r.Content.ReadFromJsonAsync<StockTransferDto>())!;
    }
    private async Task<CreatePurchaseInvoiceDto> PurchaseRequest(Guid location)
    {
        await using var db=NewDb();var s=new Supplier{Name="Scope supplier",Code=Guid.NewGuid().ToString("N")};db.Suppliers.Add(s);await db.SaveChangesAsync();return new(){SupplierId=s.Id,InventoryLocationId=location,InvoiceDate=DateOnly.FromDateTime(DateTime.UtcNow),Lines=[new(){ProductId=_product,Quantity=3,UnitCost=70},new(){ProductId=_product,Quantity=2,UnitCost=80}]};
    }
    [Fact]
    public async Task Purchasing_submits_without_stock_and_warehouse_receives_once_with_snapshots()
    {
        var l=await ScopeLocations();var request=await PurchaseRequest(l.Central);Role(AppRoles.PurchasingManager,_owner);
        var r=await _client.PostAsJsonAsync("/api/purchase-invoices",request);Assert.Equal(HttpStatusCode.Created,r.StatusCode);var invoice=(await r.Content.ReadFromJsonAsync<PurchaseInvoiceDto>())!;
        Role(AppRoles.WarehouseOperator,_owner);Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsync($"/api/purchase-invoices/{invoice.Id}/receive",null)).StatusCode);Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsync($"/api/purchase-invoices/{invoice.Id}/post",null)).StatusCode);
        await ApprovePurchase(invoice.Id); Role(AppRoles.PurchasingManager,_owner);for(var i=0;i<2;i++)Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/purchase-invoices/{invoice.Id}/post",null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsync($"/api/purchase-invoices/{invoice.Id}/receive",null)).StatusCode);Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync("/api/stock/balances")).StatusCode);
        await using(var db=NewDb()){Assert.False(await db.StockBalances.AnyAsync(b=>b.InventoryLocationId==l.Central));Assert.Empty(await db.StockMovements.ToListAsync());Assert.Equal(PurchaseInvoiceStatus.Posted,(await db.PurchaseInvoices.SingleAsync()).Status);}
        Role(AppRoles.WarehouseOperator,_owner);for(var i=0;i<2;i++){var receipt=await _client.PostAsync($"/api/purchase-invoices/{invoice.Id}/receive",null);Assert.Equal(HttpStatusCode.OK,receipt.StatusCode);var dto=(await receipt.Content.ReadFromJsonAsync<PurchaseInvoiceDto>())!;Assert.NotNull(dto.ReceivedAtUtc);Assert.Equal(_owner,dto.ReceivedByUserId);}
        await using(var db=NewDb()){Assert.Equal(5,(await db.StockBalances.SingleAsync(b=>b.InventoryLocationId==l.Central)).Quantity);var received=await db.PurchaseInvoices.SingleAsync();Assert.Equal(PurchaseInvoiceStatus.Received,received.Status);Assert.Equal(_owner,received.ReceivedByUserId);Assert.NotNull(received.ReceivedAtUtc);var moves=await db.StockMovements.OrderBy(m=>m.QuantityBefore).ToListAsync();Assert.Equal(2,moves.Count);Assert.Equal(0,moves[0].QuantityBefore);Assert.Equal(3,moves[0].QuantityAfter);Assert.Equal(3,moves[1].QuantityBefore);Assert.Equal(5,moves[1].QuantityAfter);}
    }
    [Fact]
    public async Task Purchasing_can_manage_products_but_cannot_buy_into_branches()
    {
        Role(AppRoles.PurchasingManager,_owner);Guid category;await using(var db=NewDb())category=(await db.Categories.SingleAsync()).Id;
        var p=new SaveProductDto{Name="منتج جديد",Sku="NEW-PURCHASE",CategoryId=category};Assert.Equal(HttpStatusCode.OK,(await _client.GetAsync("/api/categories")).StatusCode);Assert.Equal(HttpStatusCode.Created,(await _client.PostAsJsonAsync("/api/products",p)).StatusCode);p.Sku="EDITED-PURCHASE";Assert.Equal(HttpStatusCode.OK,(await _client.PutAsJsonAsync($"/api/products/{_product}",p)).StatusCode);
        var purchase=await PurchaseRequest(_location);Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync("/api/purchase-invoices",purchase)).StatusCode);Role(AppRoles.BranchManager,_manager);Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync("/api/purchase-invoices",purchase)).StatusCode);
    }
    [Fact]
    public async Task Central_and_branch_transfer_authority_is_enforced_for_every_action()
    {
        var l=await ScopeLocations();Role(AppRoles.WarehouseOperator,_owner);Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync("/api/stock-transfers",TransferRequest(_location,l.Central))).StatusCode);
        Role(AppRoles.BranchManager,_manager);Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync("/api/stock-transfers",TransferRequest(l.Central,_location))).StatusCode);
        // BR-TRF: a branch now sends straight to another branch; the draft waits for one finance approval.
        var direct=await CreateTransfer(_location,l.Other);Assert.Equal("بانتظار اعتماد المالية",(await _client.GetFromJsonAsync<StockTransferDto>($"/api/stock-transfers/{direct.Id}"))!.WaitingFor);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsync($"/api/stock-transfers/{direct.Id}/ship",null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{direct.Id}/cancel",null)).StatusCode);
        await using(var db=NewDb()){db.UserBranchAssignments.Add(new(){UserId=_manager,BranchId=_otherBranch});await db.SaveChangesAsync();}
        var t=await CreateTransfer(_location,l.Central);Role(AppRoles.WarehouseOperator,_owner);foreach(var action in new[]{"ship","cancel","confirm-return"})Assert.Equal(HttpStatusCode.NotFound,(await _client.PostAsync($"/api/stock-transfers/{t.Id}/{action}",null)).StatusCode);
        Role(AppRoles.BranchManager,_manager);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{t.Id}/ship",null)).StatusCode);Assert.Equal(HttpStatusCode.NotFound,(await _client.PostAsync($"/api/stock-transfers/{t.Id}/receive",null)).StatusCode);
        Role(AppRoles.WarehouseOperator,_owner);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{t.Id}/receive",null)).StatusCode);var outbound=await CreateTransfer(l.Central,l.Other);await PriceTransfer(outbound.Id,100,150,160);Role(AppRoles.WarehouseOperator,_owner);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{outbound.Id}/ship",null)).StatusCode);Assert.Equal(HttpStatusCode.NotFound,(await _client.PostAsync($"/api/stock-transfers/{outbound.Id}/receive",null)).StatusCode);
        Role(AppRoles.BranchManager,_manager);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{outbound.Id}/receive",null)).StatusCode);
        Role(AppRoles.Stakeholder,_owner);var page=await _client.GetFromJsonAsync<PagedResult<StockTransferDto>>("/api/stock-transfers");Assert.Equal(3,page!.TotalCount);
        await using var check=NewDb();Assert.Equal(8,(await check.StockBalances.SingleAsync(b=>b.InventoryLocationId==_location)).Quantity);Assert.Equal(0,(await check.StockBalances.SingleAsync(b=>b.InventoryLocationId==l.Central)).Quantity);Assert.Equal(2,(await check.StockBalances.SingleAsync(b=>b.InventoryLocationId==l.Other)).Quantity);Assert.All(await check.StockMovements.ToListAsync(),m=>{Assert.NotNull(m.QuantityBefore);Assert.Equal(m.QuantityBefore+m.QuantityChange,m.QuantityAfter);});
    }
    [Fact]
    public async Task Manager_internal_transfer_and_physical_return_preserve_baseline()
    {
        var l=await ScopeLocations();Role(AppRoles.BranchManager,_manager);var request=TransferRequest(_location,l.Same);request.Lines[0].BaselineUnitPrice=999;
        var r=await _client.PostAsJsonAsync("/api/stock-transfers",request);Assert.Equal(HttpStatusCode.Created,r.StatusCode);var t=(await r.Content.ReadFromJsonAsync<StockTransferDto>())!;Assert.Equal(100,t.Lines[0].BaselineUnitPrice);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{t.Id}/ship",null)).StatusCode);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{t.Id}/receive",null)).StatusCode);var back=await CreateTransfer(l.Same,l.Central,1);Role(AppRoles.BranchManager,_manager);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{back.Id}/ship",null)).StatusCode);
        Role(AppRoles.WarehouseOperator,_owner);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync($"/api/stock-transfers/{back.Id}/request-return",new{Reason="Return before receipt"})).StatusCode);Assert.Equal(HttpStatusCode.NotFound,(await _client.PostAsync($"/api/stock-transfers/{back.Id}/confirm-return",null)).StatusCode);
        Role(AppRoles.BranchManager,_manager);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{back.Id}/confirm-return",null)).StatusCode);
        await using var db=NewDb();Assert.Equal(100,(await db.BranchProductPrices.SingleAsync()).BaselineUnitPrice);Assert.Equal(1,(await db.BranchProductPrices.SingleAsync()).Revision);Assert.Equal(2,(await db.StockBalances.SingleAsync(b=>b.InventoryLocationId==l.Same)).Quantity);Assert.All(await db.StockMovements.ToListAsync(),m=>{Assert.NotNull(m.QuantityBefore);Assert.Equal(m.QuantityBefore+m.QuantityChange,m.QuantityAfter);});
    }
    [Fact]
    public async Task Stock_costs_movements_and_location_writes_are_scoped_including_combined_roles()
    {
        var l=await ScopeLocations();await using(var db=NewDb()){db.StockBalances.AddRange(new(){ProductId=_product,InventoryLocationId=l.Central,Quantity=6},new(){ProductId=_product,InventoryLocationId=l.Other,Quantity=9});await db.SaveChangesAsync();}
        Role(AppRoles.WarehouseOperator,_owner);var stock=await _client.GetFromJsonAsync<PagedResult<StockBalanceDto>>("/api/stock/balances");Assert.Equal(l.Central,Assert.Single(stock!.Items).InventoryLocationId);Assert.Equal(HttpStatusCode.NotFound,(await _client.GetAsync($"/api/transfer-preparation/source-costs?locationId={_location}")).StatusCode);
        var a=new CreateAdjustmentDto{ClientAdjustmentId=Guid.NewGuid(),InventoryLocationId=_location,ProductId=_product,QuantityChange=1,Reason="Count correction"};Assert.Equal(HttpStatusCode.NotFound,(await _client.PostAsJsonAsync("/api/stock-adjustments",a)).StatusCode);
        Role(AppRoles.BranchManager+","+AppRoles.PurchasingManager,_manager);stock=await _client.GetFromJsonAsync<PagedResult<StockBalanceDto>>("/api/stock/balances");Assert.Equal(_location,Assert.Single(stock!.Items).InventoryLocationId);Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync("/api/stock-adjustments",a)).StatusCode);a.InventoryLocationId=l.Other;a.ClientAdjustmentId=Guid.NewGuid();Assert.Equal(HttpStatusCode.NotFound,(await _client.PostAsJsonAsync("/api/stock-adjustments",a)).StatusCode);
        var loc=new CreateInventoryLocationDto{Name="Own store",Code="OWN2",BranchId=_branch};Assert.Equal(HttpStatusCode.Created,(await _client.PostAsJsonAsync("/api/inventory-locations",loc)).StatusCode);loc.BranchId=_otherBranch;loc.Code="OTHER2";Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync("/api/inventory-locations",loc)).StatusCode);loc.BranchId=null;Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync("/api/inventory-locations",loc)).StatusCode);
        Role(AppRoles.WarehouseOperator,_owner);Assert.Empty((await _client.GetFromJsonAsync<PagedResult<StockMovementDto>>("/api/stock/movements"))!.Items);Assert.Empty((await _client.GetFromJsonAsync<PagedResult<AdjustmentDto>>("/api/stock-adjustments"))!.Items);
    }
    [Fact]
    public async Task Salary_picker_only_lists_active_assigned_sellers_and_rejects_outside_employee()
    {
        Role(AppRoles.BranchManager,_manager);Assert.Equal(_seller,Assert.Single((await _client.GetFromJsonAsync<List<StaffLookupDto>>(Base+"/staff"))!).Id);
        Role(AppRoles.FinanceManager,_owner);var e=Expense();foreach(var id in new Guid?[]{null,_manager}){e.EmployeeUserId=id;Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync(Base+"/expenses",e)).StatusCode);}
        await using(var db=NewDb()){db.UserBranchAssignments.Remove(await db.UserBranchAssignments.SingleAsync(a=>a.UserId==_seller));db.UserBranchAssignments.Add(new(){UserId=_seller,BranchId=_otherBranch});await db.SaveChangesAsync();}
        Assert.Empty((await _client.GetFromJsonAsync<List<StaffLookupDto>>(Base+"/staff"))!);e.EmployeeUserId=_seller;Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync(Base+"/expenses",e)).StatusCode);
    }
    [Fact]
    public async Task Sale_return_and_adjustment_snapshots_match_actual_balances()
    {
        var sale=await Post();Role(AppRoles.BranchManager,_manager);Assert.Equal(HttpStatusCode.OK,(await ReturnSale(sale,ReturnRequest(sale))).StatusCode);Role(AppRoles.BranchManager+","+AppRoles.FinanceManager,_manager);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync("/api/stock-adjustments",new CreateAdjustmentDto{ClientAdjustmentId=Guid.NewGuid(),InventoryLocationId=_location,ProductId=_product,QuantityChange=2,Reason="Verified count"})).StatusCode);
        var page=await _client.GetFromJsonAsync<PagedResult<StockMovementDto>>("/api/stock/movements");Assert.Equal(3,page!.Items.Count);var m=Assert.Single(page.Items,x=>x.MovementType=="Sale");Assert.Equal(10,m.QuantityBefore);Assert.Equal(8,m.QuantityAfter);m=Assert.Single(page.Items,x=>x.MovementType=="SalesReturn");Assert.Equal(8,m.QuantityBefore);Assert.Equal(9,m.QuantityAfter);m=Assert.Single(page.Items,x=>x.MovementType=="Adjustment");Assert.Equal(9,m.QuantityBefore);Assert.Equal(11,m.QuantityAfter);
    }
    [Fact]
    public async Task Legacy_posted_upgrade_preserves_stock_and_does_not_invent_receiver()
    {
        var request=await PurchaseRequest(_location);var posted=DateTime.UtcNow.AddDays(-2);posted=posted.AddTicks(-(posted.Ticks%10));/* PostgreSQL keeps microseconds */Guid id;
        await using(var db=NewDb())
        {
            var old=new MarketApp.Domain.Entity.Purchasing.PurchaseInvoice{Number="LEGACY",SupplierId=request.SupplierId,InventoryLocationId=_location,InvoiceDate=request.InvoiceDate,Status=PurchaseInvoiceStatus.Posted,PostedAtUtc=posted};id=old.Id;db.PurchaseInvoices.Add(old);await db.SaveChangesAsync();
            var migration=new MarketApp.Infrastructure.Migrations.SeparatePurchaseReceiptAndStockSnapshots();var sql=Assert.Single(migration.UpOperations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>());await db.Database.ExecuteSqlRawAsync(sql.Sql);
        }
        await using var check=NewDb();var upgraded=await check.PurchaseInvoices.SingleAsync(i=>i.Id==id);Assert.Equal(PurchaseInvoiceStatus.Received,upgraded.Status);Assert.Equal(posted,upgraded.ReceivedAtUtc);Assert.Null(upgraded.ReceivedByUserId);Assert.Equal(10,(await check.StockBalances.SingleAsync()).Quantity);Assert.Empty(await check.StockMovements.ToListAsync());
        Role(AppRoles.Stakeholder,_owner);Assert.Equal(HttpStatusCode.OK,(await _client.GetAsync($"/api/purchase-invoices/{id}")).StatusCode);Role(AppRoles.WarehouseOperator,_owner);Assert.Equal(HttpStatusCode.NotFound,(await _client.GetAsync($"/api/purchase-invoices/{id}")).StatusCode);
    }
}
