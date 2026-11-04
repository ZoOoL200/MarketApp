using System.ComponentModel.DataAnnotations;
using System.Net;
using MarketApp.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace MarketApp.Web.Pages.Account;
[AllowAnonymous,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class ConfirmEmailModel(AuthApiClient api):PageModel
{
[BindProperty(SupportsGet=true)]public Guid UserId{get;set;}
[BindProperty(SupportsGet=true),Required,StringLength(4096)]public string Token{get;set;}="";
public bool Done{get;private set;}
public void OnGet(){Response.Headers["Referrer-Policy"]="no-referrer";}
public async Task<IActionResult> OnPostAsync()
{
Response.Headers["Referrer-Policy"]="no-referrer";if(!ModelState.IsValid)return Page();
try{Done=await api.AccountActionAsync("confirm-email",new{UserId,Token},HttpContext.RequestAborted);if(!Done)ModelState.AddModelError("","الرابط غير صالح أو انتهت صلاحيته، أو البيانات غير صحيحة. اطلب رابطاً جديداً.");}
catch(HttpRequestException ex)when(ex.StatusCode==HttpStatusCode.TooManyRequests){ModelState.AddModelError("","محاولات كثيرة. انتظر قليلاً ثم حاول مرة أخرى.");}
catch(Exception ex)when(ex is HttpRequestException or OperationCanceledException){ModelState.AddModelError("","تعذر الاتصال بالخدمة. حاول لاحقاً.");}
return Page();
}
}
