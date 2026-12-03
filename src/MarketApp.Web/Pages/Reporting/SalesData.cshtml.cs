using System.Net;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MarketApp.Web.Pages.Reporting;

[Authorize(Roles = "FinanceManager,BranchManager")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SalesDataModel(PortalApiClient api) : PageModel
{
    public Task<IActionResult> OnGetBranchesAsync() => Read<List<ReportChoice>>("api/sales-reports/branches");
    public Task<IActionResult> OnGetReportAsync(Guid branch, DateOnly date, string period)
    {
        if (!ModelState.IsValid || branch == Guid.Empty || period is not ("day" or "month"))
            return Task.FromResult<IActionResult>(BadRequest());
        return Read<SalesActivityReport>(FormattableString.Invariant($"api/sales-reports/{branch}?date={date:yyyy-MM-dd}&period={period}"));
    }
    private async Task<IActionResult> Read<T>(string path)
    {
        try
        {
            var session = User.FindFirst(WebSessionStore.ClaimType)?.Value;
            return new JsonResult(await api.GetAsync<T>(session, path, HttpContext.RequestAborted));
        }
        catch (PortalApiException ex) { return StatusCode((int)ex.StatusCode); }
        catch (HttpRequestException ex) { return StatusCode((int)(ex.StatusCode ?? HttpStatusCode.BadGateway)); }
        catch (OperationCanceledException) when (!HttpContext.RequestAborted.IsCancellationRequested)
        { return StatusCode(StatusCodes.Status504GatewayTimeout); }
    }
}
