using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Branches;
using MarketApp.Application.DTOs.InventoryLocations;
using MarketApp.Application.DTOs.Stock;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.DTOs.Users;
using MarketApp.Domain.Entity.Inventory;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;
public sealed partial class SalesApiTests
{
    [Fact]
    public async Task Portal_scope_filters_before_count_and_pagination()
    {
        Guid otherLocation;
        await using(var db=NewDb())
        {
            var l=new MarketApp.Domain.Entity.Main.InventoryLocation{BranchId=_otherBranch,Name="Other",Code="OTHER"};otherLocation=l.Id;db.InventoryLocations.Add(l);db.StockBalances.Add(new(){ProductId=_product,InventoryLocationId=l.Id,Quantity=77});await db.SaveChangesAsync();
        }
        Role(AppRoles.BranchManager,_manager);
        var branches=await _client.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches?PageSize=1");Assert.Equal(1,branches!.TotalCount);Assert.Equal(_branch,Assert.Single(branches.Items).Id);
        Assert.Equal(HttpStatusCode.NotFound,(await _client.GetAsync($"/api/branches/{_otherBranch}")).StatusCode);
        var locations=await _client.GetFromJsonAsync<PagedResult<InventoryLocationDto>>("/api/inventory-locations");Assert.Equal(_location,Assert.Single(locations!.Items).Id);
        var stock=await _client.GetFromJsonAsync<PagedResult<StockBalanceDto>>("/api/stock/balances");Assert.Equal(1,stock!.TotalCount);Assert.Equal(_location,Assert.Single(stock.Items).InventoryLocationId);
        stock=await _client.GetFromJsonAsync<PagedResult<StockBalanceDto>>($"/api/stock/balances?InventoryLocationId={otherLocation}");Assert.Empty(stock!.Items);
        Role(AppRoles.WarehouseOperator,_owner);branches=await _client.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches");Assert.Equal(2,branches!.TotalCount);
        Role(AppRoles.SystemAdmin,_owner);Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync("/api/branches")).StatusCode);
    }
    [Theory]
    [InlineData(AppRoles.Stakeholder)]
    [InlineData(AppRoles.BranchManager)]
    [InlineData(AppRoles.PurchasingManager)]
    [InlineData(AppRoles.WarehouseOperator)]
    [InlineData(AppRoles.SystemAdmin)]
    public async Task Every_portal_role_can_read_own_profile(string role)
    {
        Role(role,_manager);var response=await _client.GetAsync("/api/auth/profile");Assert.Equal(HttpStatusCode.OK,response.StatusCode);Assert.Equal(_manager,(await response.Content.ReadFromJsonAsync<UserDetailsDto>())!.Id);
    }
    [Fact]
    public async Task Transfer_receipt_always_requires_destination_assignment()
    {
        Guid own,other;
        await using(var db=NewDb())
        {
            var central=new MarketApp.Domain.Entity.Main.InventoryLocation{Name="Central",Code="CENTRAL"};var destination=new MarketApp.Domain.Entity.Main.InventoryLocation{Name="Other",Code="OTHER",BranchId=_otherBranch};db.InventoryLocations.AddRange(central,destination);
            var a=new StockTransfer{Number="SCOPE-A",SourceLocationId=central.Id,DestinationLocationId=_location};var b=new StockTransfer{Number="SCOPE-B",SourceLocationId=central.Id,DestinationLocationId=destination.Id};db.StockTransfers.AddRange(a,b);await db.SaveChangesAsync();own=a.Id;other=b.Id;
        }
        Role(AppRoles.BranchManager,_manager);var page=await _client.GetFromJsonAsync<PagedResult<StockTransferDto>>("/api/stock-transfers?PageSize=1");Assert.Equal(1,page!.TotalCount);Assert.Equal(own,Assert.Single(page.Items).Id);Assert.Equal("Central",page.Items[0].SourceLocationName);
        Assert.Equal(HttpStatusCode.NotFound,(await _client.GetAsync($"/api/stock-transfers/{other}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await _client.PostAsync($"/api/stock-transfers/{other}/receive",null)).StatusCode);
        Role(AppRoles.Stakeholder+","+AppRoles.BranchManager,_manager);
        Assert.Equal(HttpStatusCode.OK,(await _client.GetAsync($"/api/stock-transfers/{other}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await _client.PostAsync($"/api/stock-transfers/{other}/receive",null)).StatusCode);
        Role(AppRoles.WarehouseOperator,_owner);Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsync($"/api/stock-transfers/{own}/receive",null)).StatusCode);
    }
    [Fact]
    public async Task Operational_roles_are_required_and_sellers_cannot_read_financial_records()
    {
        Role(AppRoles.Stakeholder,_owner);Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync("/api/purchase-invoices",new{})).StatusCode);Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync("/api/stock-transfers",new{})).StatusCode);
        Role(AppRoles.Seller,_seller);foreach(var path in new[]{"/api/stock/balances","/api/stock-costs","/api/stock-transfers","/api/admin/stakeholders"})Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(path)).StatusCode);
    }
    [Fact]
    public async Task Staff_directory_hides_private_data_and_requires_branch_access()
    {
        Role(AppRoles.BranchManager,_manager);var response=await _client.GetAsync(Base+"/staff");Assert.Equal(HttpStatusCode.OK,response.StatusCode);var text=await response.Content.ReadAsStringAsync();Assert.DoesNotContain("email",text,StringComparison.OrdinalIgnoreCase);Assert.DoesNotContain("password",text,StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync($"/api/branches/{_otherBranch}/staff")).StatusCode);Role(AppRoles.Seller,_seller);Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(Base+"/staff")).StatusCode);
    }
    [Fact]
    public async Task Staff_search_filters_total_count()
    {
        Role(AppRoles.Stakeholder,_owner);var result=await _client.GetFromJsonAsync<PagedResult<UserDetailsDto>>($"/api/users?Search={_manager}&PageSize=1");Assert.Equal(1,result!.TotalCount);Assert.Equal(_manager,Assert.Single(result.Items).Id);
    }
}
