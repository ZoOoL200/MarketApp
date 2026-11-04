using System.ComponentModel.DataAnnotations;
using System.Net;
using MarketApp.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace MarketApp.Web.Pages.Account;
[AllowAnonymous,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class ResetPasswordModel(AuthApiClient api):PageModel
{
[BindProperty(SupportsGet=true)]public Guid UserId{get;set;}
[BindProperty(SupportsGet=true),Required,StringLength(4096)]public string Token{get;set;}="";
[BindProperty,Required,StringLength(1024,MinimumLength=4)]public string NewPassword{get;set;}="";
[BindProperty,Required,Compare(nameof(NewPassword))]public string ConfirmPassword{get;set;}="";
public bool Done{get;private set;}
public void OnGet(){Response.Headers["Referrer-Policy"]="no-referrer";}
public async Task<IActionResult> OnPostAsync()
{
Response.Headers["Referrer-Policy"]="no-referrer";if(!ModelState.IsValid)return Page();
try{Done=await api.AccountActionAsync("reset-password",new{UserId,Token,NewPassword,ConfirmPassword},HttpContext.RequestAborted);if(!Done)ModelState.AddModelError("","الرابط غير صالح أو انتهت صلاحيته، أو البيانات غير صحيحة. اطلب رابطاً جديداً.");}
catch(HttpRequestException ex)when(ex.StatusCode==HttpStatusCode.TooManyRequests){ModelState.AddModelError("","محاولات كثيرة. انتظر قليلاً ثم حاول مرة أخرى.");}
catch(Exception ex)when(ex is HttpRequestException or OperationCanceledException){ModelState.AddModelError("","تعذر الاتصال بالخدمة. حاول لاحقاً.");}
return Page();
}
}
