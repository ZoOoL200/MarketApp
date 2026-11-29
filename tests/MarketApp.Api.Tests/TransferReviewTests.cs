using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Api.Tests;
public sealed partial class SalesApiTests
{
    private async Task PriceTransfer(Guid id,decimal b,decimal m,decimal s)
    {
        Role(AppRoles.FinanceManager,_owner);
        var r=await _client.PostAsJsonAsync($"/api/transfer-reviews/{id}/finance",new[]{new TransferReviewPrice(_product,b,m,s)});
        Assert.True(r.IsSuccessStatusCode,await r.Content.ReadAsStringAsync());
    }
    private async Task ApproveInbound(Guid id)
    {
        Role(AppRoles.FinanceManager,_owner);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync($"/api/transfer-reviews/{id}/finance",Array.Empty<TransferReviewPrice>())).StatusCode);
        Role(AppRoles.WarehouseOperator,_owner);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/transfer-reviews/{id}/central",null)).StatusCode);
    }
    [Fact]
    public async Task Cross_branch_via_central_requires_one_pricing_decision_and_two_physical_receipts()
    {
        var sites=await ScopeLocations();
        Role(AppRoles.BranchManager,_manager);
        var request=TransferRequest(_location,sites.Central); request.FinalLocationId=sites.Other;
        var create=await _client.PostAsJsonAsync("/api/stock-transfers",request);
        Assert.Equal(HttpStatusCode.Created,create.StatusCode);
        var t=(await create.Content.ReadFromJsonAsync<StockTransferDto>())!;
        string review=$"/api/transfer-reviews/{t.Id}", move=$"/api/stock-transfers/{t.Id}";
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsync(move+"/ship",null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync(review+"/finance",Array.Empty<TransferReviewPrice>())).StatusCode);
        Role(AppRoles.WarehouseOperator,_owner);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsync(review+"/central",null)).StatusCode);
        Role(AppRoles.FinanceManager,_owner);
        var queue=await _client.GetFromJsonAsync<PagedResult<TransferReviewRow>>("/api/transfer-reviews/finance");
        Assert.True(Assert.Single(queue!.Items).NeedsPrices);
        Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync(review+"/finance",new[]{new TransferReviewPrice(_product,12,10,15)})).StatusCode);
        await PriceTransfer(t.Id,10,12,15);
        Role(AppRoles.BranchManager,_manager);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsync(move+"/ship",null)).StatusCode);
        Role(AppRoles.WarehouseOperator,_owner);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync(review+"/central",null)).StatusCode);
        await using(var db=NewDb()){Assert.Empty(await db.StockMovements.ToListAsync());Assert.Single(await db.StockTransfers.ToListAsync());}
        Role(AppRoles.BranchManager,_manager);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync(move+"/ship",null)).StatusCode);
        Role(AppRoles.WarehouseOperator,_owner);
        for(int i=0;i<2;i++)Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync(move+"/receive",null)).StatusCode);
        Guid child;
        await using(var db=NewDb()){
            var next=Assert.Single(await db.StockTransfers.Where(x=>x.ParentTransferId==t.Id).ToListAsync());
            child=next.Id; Assert.Equal(sites.Central,next.SourceLocationId);Assert.Equal(sites.Other,next.DestinationLocationId);
            Assert.Equal(2m,(await db.StockBalances.SingleAsync(x=>x.InventoryLocationId==sites.Central)).Quantity);
            Assert.Empty(await db.StockBalances.Where(x=>x.InventoryLocationId==sites.Other).ToListAsync());
            db.UserBranchAssignments.Add(new(){UserId=_manager,BranchId=_otherBranch});await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{child}/ship",null)).StatusCode);
        Role(AppRoles.BranchManager,_manager);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{child}/receive",null)).StatusCode);
        await using var final=NewDb();
        var price=await final.BranchProductPrices.SingleAsync(p=>p.BranchId==_otherBranch);
        Assert.Equal(10m,price.BaselineUsd); Assert.Equal(12m,price.MinimumSellingUsd);Assert.Equal(15m,price.SuggestedUsd);
        Assert.Null(price.MinimumSellingPrice); // USD agreement is valid before the first official rate.
        Assert.Equal(4,await final.StockMovements.CountAsync());
    }
}
