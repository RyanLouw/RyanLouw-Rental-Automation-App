using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using RLRentalApp.Core.Models.ViewModels;
namespace RLRentalApp.Web.Services;

public sealed class DriveAuthorizationService(IDataProtectionProvider protection,GoogleDriveClient drive,TimeProvider clock)
{
    private const string Cookie="RLRentalV2.DriveChallenge";
    private readonly IDataProtector stateProtector=protection.CreateProtector("RLRentalApp.V2.DriveOAuthState");
    public string Begin(HttpContext http,string actorId,string folder)
    {
        var state=new DriveOAuthState(WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32)),
            WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(48)),actorId,folder,clock.GetUtcNow().AddMinutes(10));
        var url=drive.AuthorizationUrl(state.State,state.Verifier);
        http.Response.Cookies.Append(Cookie,stateProtector.Protect(JsonSerializer.Serialize(state)),new CookieOptions{
            HttpOnly=true,Secure=http.Request.IsHttps,SameSite=SameSiteMode.Lax,MaxAge=TimeSpan.FromMinutes(10),Path="/Admin/Integrations"});
        return url;
    }
    public DriveOAuthState? Consume(HttpContext http,string actorId,string? state)
    {
        http.Response.Cookies.Delete(Cookie,new CookieOptions{Path="/Admin/Integrations",Secure=http.Request.IsHttps,SameSite=SameSiteMode.Lax});
        if(string.IsNullOrWhiteSpace(state)||!http.Request.Cookies.TryGetValue(Cookie,out var cookie))return null;
        try
        {
            var value=JsonSerializer.Deserialize<DriveOAuthState>(stateProtector.Unprotect(cookie));
            return value is not null&&value.ActorId==actorId&&clock.GetUtcNow()<=value.Expires&&
                CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(value.State),Encoding.UTF8.GetBytes(state))?value:null;
        }
        catch(CryptographicException){return null;}
        catch(JsonException){return null;}
    }
}
