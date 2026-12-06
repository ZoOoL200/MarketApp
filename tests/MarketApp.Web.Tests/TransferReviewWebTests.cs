using MarketApp.Web.Components.Pages;
namespace MarketApp.Web.Tests;
public sealed partial class PortalWebTests
{
    [Theory]
    [InlineData("FinanceManager","finance",true)]
    [InlineData("WarehouseOperator","central",false)]
    public async Task Review_queue_renders_prices_only_for_finance(string role,string stage,bool edit)
    {
        var id=Guid.NewGuid();
        using var stub=new ApiStub{Respond=_=>new {items=new[]{new {id,number="TR-TEST",source="A",destination="B",
            finalDestination="C",needsPrices=true,lines=new[]{new {productId=Guid.NewGuid(),name="Test product",quantity=2m}}}},totalCount=1,pageNumber=1,pageSize=10}};
        var html=await RenderScope<TransferReviews>(stub,[role]);
        Assert.StartsWith("/api/transfer-reviews/"+stage,Assert.Single(stub.Requests).Path);
        Assert.Contains("TR-TEST",html);Assert.Contains("Test product",html);
        Assert.Equal(edit,html.Contains("type=\"number\""));
    }
}
