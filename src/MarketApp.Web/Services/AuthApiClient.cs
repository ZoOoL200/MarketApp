using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MarketApp.Web.Models.Authentication;

namespace MarketApp.Web.Services;

public sealed class AuthApiClient(HttpClient httpClient)
{
    public async Task<bool> AccountActionAsync(string action,object body,CancellationToken ct=default)
    {
        if(action is not ("forgot-password" or "reset-password" or "confirm-email"))throw new ArgumentOutOfRangeException(nameof(action));
        using var response=await httpClient.PostAsJsonAsync("api/auth/"+action,body,ct);
        if(response.StatusCode==HttpStatusCode.BadRequest)return false;
        response.EnsureSuccessStatusCode();return true;
    }
    public async Task<LoginResponse?> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PostAsJsonAsync(
            "api/auth/login",
            request,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<LoginResponse>(
            cancellationToken: cancellationToken);
    }

    public async Task<CurrentUserResponse?> GetCurrentUserAsync(
        string accessToken,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "api/auth/me");

        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await httpClient.SendAsync(
            request,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        return await response.Content
            .ReadFromJsonAsync<CurrentUserResponse>(
                cancellationToken: cancellationToken);
    }

    public async Task LogoutAsync(
        string accessToken,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "api/auth/logout");

        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await httpClient.SendAsync(
            request,
            cancellationToken);

        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            response.EnsureSuccessStatusCode();
        }
    }


    public async Task<UserProfileResponse?> GetUserProfileAsync(
    Guid userId,
    string accessToken,
    CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "api/auth/profile");

        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await httpClient.SendAsync(
            request,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<UserProfileResponse>(
            cancellationToken: cancellationToken);
    }

    public async Task<LoginResponse?> RefreshAsync(
    string refreshToken,
    CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PostAsJsonAsync(
            "api/auth/refresh",
            new RefreshRequest(refreshToken),
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<LoginResponse>(
            cancellationToken: cancellationToken);
    }




}