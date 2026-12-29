using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Web.Services;

public sealed class GoogleDriveClient(HttpClient http,IConfiguration configuration,IDataProtectionProvider protection)
{
    private const string DriveScope="https://www.googleapis.com/auth/drive.file";
    private const string Files="https://www.googleapis.com/drive/v3/files";
    private readonly IDataProtector tokens=protection.CreateProtector("RLRentalApp.V2.DriveToken");
    private string ClientId=>configuration["GoogleDrive:ClientId"]??"";
    private string ClientSecret=>configuration["GoogleDrive:ClientSecret"]??"";
    private string RedirectUri=>configuration["GoogleDrive:RedirectUri"]??"http://localhost:5178/Admin/Integrations/GoogleCallback";
    public bool Configured=>configuration["RentalDemo:Mode"] != "UpgradeTest" && configuration.GetValue<bool>("GoogleDrive:AllowExternalUploads") &&
        !string.IsNullOrWhiteSpace(ClientId)&&!string.IsNullOrWhiteSpace(ClientSecret)&&
        Uri.TryCreate(RedirectUri,UriKind.Absolute,out var uri)&&(uri.Scheme=="https"||uri.Scheme=="http"&&uri.IsLoopback)
        &&uri.AbsolutePath=="/Admin/Integrations/GoogleCallback";

    public string AuthorizationUrl(string state,string verifier)
    {
        if(!Configured)throw new InvalidOperationException("Google Drive is disabled or missing configuration.");
        return QueryHelpers.AddQueryString("https://accounts.google.com/o/oauth2/v2/auth",new Dictionary<string,string?>{
            ["client_id"]=ClientId,["redirect_uri"]=RedirectUri,["response_type"]="code",["scope"]="openid email "+DriveScope,
            ["access_type"]="offline",["prompt"]="consent",["state"]=state,["code_challenge_method"]="S256",
            ["code_challenge"]=WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))});
    }

    public async Task<DriveConnectionDto> ConnectAsync(string code,string verifier,string rootName,CancellationToken ct)
    {
        var token=await TokenAsync(new(){["grant_type"]="authorization_code",["code"]=code,["code_verifier"]=verifier,["redirect_uri"]=RedirectUri},ct);
        if(!token.TryGetProperty("refresh_token",out var refresh)||string.IsNullOrWhiteSpace(refresh.GetString()))
            throw new InvalidOperationException("Google did not issue offline access. Reconnect and grant consent.");
        var scope=token.GetProperty("scope").GetString()??"";
        if(!scope.Split(' ').Contains(DriveScope))throw new InvalidOperationException("Drive file permission was not granted.");
        var access=token.GetProperty("access_token").GetString()!;
        var user=await RequestAsync(HttpMethod.Get,"https://openidconnect.googleapis.com/v1/userinfo",access,null,ct);
        if(!user.TryGetProperty("email_verified",out var verified)||verified.ValueKind!=JsonValueKind.True)
            throw new InvalidOperationException("Google account email could not be verified.");
        var root=await FolderAsync("root",rootName,Hash("root|"+rootName),access,ct);
        return new(user.GetProperty("sub").GetString()!,user.GetProperty("email").GetString()!,root,rootName,tokens.Protect(refresh.GetString()!));
    }

    public async Task<string> RefreshAsync(DriveConnectionDto connection,CancellationToken ct)
    {
        var result=await TokenAsync(new(){["grant_type"]="refresh_token",["refresh_token"]=tokens.Unprotect(connection.ProtectedToken)},ct);
        return result.GetProperty("access_token").GetString()!;
    }

    private async Task<JsonElement> TokenAsync(Dictionary<string,string> fields,CancellationToken ct)
    {
        if(!Configured)throw new InvalidOperationException("Google Drive uploads are disabled or configuration is missing.");
        fields["client_id"]=ClientId;fields["client_secret"]=ClientSecret;
        using var response=await http.PostAsync("https://oauth2.googleapis.com/token",new FormUrlEncodedContent(fields),ct);
        return await ReadAsync(response,ct);
    }

    public async Task<string> GenerateIdAsync(string access,CancellationToken ct)
    {
        var result=await RequestAsync(HttpMethod.Get,Files+"/generateIds?count=1&space=drive&type=files",access,null,ct);
        return result.GetProperty("ids")[0].GetString()!;
    }

    public async Task<string> UploadAsync(StorageWorkDto job,string id,string access,CancellationToken ct)
    {
        // Drive-generated ID persisted before upload: a retry checks the same file, never creates a second PDF.
        using(var request=new HttpRequestMessage(HttpMethod.Get,Files+"/"+Uri.EscapeDataString(id)+"?fields=id,trashed,appProperties"))
        {
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",access);
            using var existing=await http.SendAsync(request,ct);
            if(existing.StatusCode!=HttpStatusCode.NotFound)
            {
                var file=await ReadAsync(existing,ct);
                if(file.GetProperty("trashed").GetBoolean()||file.GetProperty("appProperties").GetProperty("rentalJob").GetString()!=job.Key)
                    throw new InvalidOperationException("Reserved Drive file does not match this archive.");
                return id;
            }
        }
        var property=await FolderAsync(job.RootId,$"{job.PropertyName} ({job.PropertyId})",Hash(job.RootId+"|property|"+job.PropertyId),access,ct);
        var year=await FolderAsync(property,job.Month.ToString("yyyy"),Hash(property+"|"+job.Month.ToString("yyyy")),access,ct);
        var month=await FolderAsync(year,job.Month.ToString("MM"),Hash(year+"|"+job.Month.ToString("MM")),access,ct);
        var category=await FolderAsync(month,job.Category,Hash(month+"|"+job.Category),access,ct);
        using var start=new HttpRequestMessage(HttpMethod.Post,"https://www.googleapis.com/upload/drive/v3/files?uploadType=resumable&fields=id");
        start.Headers.Authorization=new AuthenticationHeaderValue("Bearer",access);
        start.Headers.Add("X-Upload-Content-Type","application/pdf");
        start.Headers.Add("X-Upload-Content-Length",job.Content.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.Content=JsonContent.Create(new {id,name=job.FileName,mimeType="application/pdf",parents=new[]{category},appProperties=new {rentalJob=job.Key}});
        using var response=await http.SendAsync(start,ct);
        if(!response.IsSuccessStatusCode)throw new HttpRequestException($"Drive upload session failed (HTTP {(int)response.StatusCode}).");
        var location=response.Headers.Location;
        if(location is null||!location.IsAbsoluteUri||location.Scheme!="https"||!(location.Host=="www.googleapis.com"||location.Host.EndsWith(".googleapis.com",StringComparison.Ordinal)))
            throw new InvalidOperationException("Unexpected Google upload endpoint.");
        using var put=new HttpRequestMessage(HttpMethod.Put,location);
        put.Headers.Authorization=new AuthenticationHeaderValue("Bearer",access);
        put.Content=new ByteArrayContent(job.Content);
        put.Content.Headers.ContentType=new MediaTypeHeaderValue("application/pdf");
        put.Content.Headers.ContentRange=new ContentRangeHeaderValue(0,job.Content.Length-1,job.Content.Length);
        using var completed=await http.SendAsync(put,ct);
        var result=await ReadAsync(completed,ct);
        if(result.GetProperty("id").GetString()!=id)throw new InvalidOperationException("Drive returned an unexpected file identifier.");
        return id;
    }

    private async Task<string> FolderAsync(string parent,string name,string marker,string access,CancellationToken ct)
    {
        var query=$"trashed = false and mimeType = 'application/vnd.google-apps.folder' and '{Escape(parent)}' in parents and appProperties has {{ key='rentalFolder' and value='{marker}' }}";
        var list=await RequestAsync(HttpMethod.Get,Files+"?fields=files(id)&q="+Uri.EscapeDataString(query),access,null,ct);
        if(list.GetProperty("files").GetArrayLength()>0)return list.GetProperty("files")[0].GetProperty("id").GetString()!;
        var folder=await RequestAsync(HttpMethod.Post,Files+"?fields=id",access,new {name,mimeType="application/vnd.google-apps.folder",parents=new[]{parent},appProperties=new {rentalFolder=marker}},ct);
        return folder.GetProperty("id").GetString()!;
    }
    private async Task<JsonElement> RequestAsync(HttpMethod method,string uri,string access,object? body,CancellationToken ct)
    {
        using var request=new HttpRequestMessage(method,uri);
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",access);
        if(body is not null)request.Content=JsonContent.Create(body);
        using var response=await http.SendAsync(request,ct);
        return await ReadAsync(response,ct);
    }
    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response,CancellationToken ct)
    {
        if(!response.IsSuccessStatusCode)throw new HttpRequestException($"Google request failed (HTTP {(int)response.StatusCode}).");
        using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return json.RootElement.Clone();
    }
    private static string Hash(string input)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
    private static string Escape(string input)=>input.Replace("\\","\\\\").Replace("'","\\'");
}
