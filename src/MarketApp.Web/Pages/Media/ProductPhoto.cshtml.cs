using System.Net;
using MarketApp.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MarketApp.Web.Pages.Media;

[Authorize(Roles = "Stakeholder,PurchasingManager,WarehouseOperator,BranchManager")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProductPhotoModel(
    ProductsApiClient productsApi) : PageModel
{
    public async Task<IActionResult> OnGetAsync(
        Guid productId,
        Guid photoId)
    {
        var sessionKey = User.FindFirst(
            WebSessionStore.ClaimType)?.Value;

        try
        {
            var image = await productsApi.GetPhotoAsync(
                sessionKey,
                productId,
                photoId,
                HttpContext.RequestAborted);

            if (image is null)
            {
                return NotFound();
            }

            Response.Headers["X-Content-Type-Options"] = "nosniff";

            return File(image.Bytes, image.ContentType);
        }
        catch (HttpRequestException exception)
            when (exception.StatusCode == HttpStatusCode.Unauthorized)
        {
            return StatusCode(StatusCodes.Status401Unauthorized);
        }
        catch (HttpRequestException exception)
            when (exception.StatusCode == HttpStatusCode.Forbidden)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status502BadGateway);
        }
        catch (OperationCanceledException)
            when (!HttpContext.RequestAborted.IsCancellationRequested)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}