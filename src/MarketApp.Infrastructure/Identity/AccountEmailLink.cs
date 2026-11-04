using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
namespace MarketApp.Infrastructure.Identity;
internal static class AccountEmailLink
{
    public static string? Create(IConfiguration? configuration,string path,Guid userId,string token)
    {
        var value=configuration?["WebApp:PublicUrl"];
        if(string.IsNullOrWhiteSpace(value))return null;
        if(!Uri.TryCreate(value,UriKind.Absolute,out var root)||root.Scheme!=Uri.UriSchemeHttps||!string.IsNullOrEmpty(root.UserInfo)||!string.IsNullOrEmpty(root.Query)||!string.IsNullOrEmpty(root.Fragment))throw new InvalidOperationException("WebApp:PublicUrl must be an absolute HTTPS URL.");
        return QueryHelpers.AddQueryString(root.AbsoluteUri.TrimEnd('/')+"/"+path.TrimStart('/'),new Dictionary<string,string?>{{"userId",userId.ToString()},{"token",token}});
    }
}
