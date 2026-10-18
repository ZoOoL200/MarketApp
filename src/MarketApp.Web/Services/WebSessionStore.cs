using System.Security.Cryptography;
using System.Text.Json;
using MarketApp.Web.Models.Authentication;
using Microsoft.Extensions.Caching.Memory;

namespace MarketApp.Web.Services;

public sealed class WebSessionStore(
    IMemoryCache cache,
    ILogger<WebSessionStore> logger)
{
    public const string ClaimType = "market:web_session";

    private static readonly TimeSpan RefreshBeforeExpiry =
        TimeSpan.FromMinutes(2);

    private static readonly TimeSpan ValidationInterval =
        TimeSpan.FromMinutes(1);

    private sealed class WebSession
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);

        public Guid UserId { get; init; }

        public Guid ApiSessionId { get; init; }

        public string AccessToken { get; set; } = string.Empty;

        public string RefreshToken { get; set; } = string.Empty;

        public DateTimeOffset AccessExpiresAtUtc { get; set; }

        public DateTimeOffset ExpiresAtUtc { get; init; }

        public DateTimeOffset LastValidatedAtUtc { get; set; }

        public volatile bool Revoked;
    }

    public static DateTimeOffset GetSessionExpiry(DateTime value)
    {
        return new DateTimeOffset(
            DateTime.SpecifyKind(value, DateTimeKind.Utc));
    }

    public string Create(
        LoginResponse login,
        CurrentUserResponse user,
        DateTimeOffset requestStartedAt)
    {
        if (!HasValidTokens(login))
        {
            throw new HttpRequestException(
                "The authentication response is invalid.");
        }

        var key = Convert.ToHexString(
            RandomNumberGenerator.GetBytes(32));

        var session = new WebSession
        {
            UserId = user.UserId,
            ApiSessionId = user.SessionId,
            AccessToken = login.AccessToken,
            RefreshToken = login.RefreshToken,

            // Allow a small margin for request time and clock differences.
            AccessExpiresAtUtc = requestStartedAt.AddSeconds(
                login.ExpiresIn - 30),

            ExpiresAtUtc = GetSessionExpiry(
                login.SessionExpiresAtUtc),

            LastValidatedAtUtc = DateTimeOffset.UtcNow
        };

        cache.Set(
            CacheKey(key),
            session,
            session.ExpiresAtUtc);

        return key;
    }

    public bool IsActive(string? key)
    {
        var session = Find(key);

        return session is not null && IsAlive(session);
    }

    public async Task<string?> GetAccessTokenAsync(
        string? key,
        AuthApiClient api,
        CancellationToken cancellationToken = default)
    {
        var session = Find(key);

        if (session is null || string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        await session.Gate.WaitAsync(cancellationToken);

        try
        {
            if (!IsAlive(session))
            {
                Invalidate(key, session);
                return null;
            }

            if (!await RefreshIfNeededAsync(key, session, api))
            {
                return null;
            }

            if (!IsAlive(session))
            {
                Invalidate(key, session);
                return null;
            }

            var now = DateTimeOffset.UtcNow;

            if (now - session.LastValidatedAtUtc >= ValidationInterval)
            {
                var user = await api.GetCurrentUserAsync(
                    session.AccessToken,
                    cancellationToken);

                if (user is null
                    || user.UserId != session.UserId
                    || user.SessionId != session.ApiSessionId
                    || !user.Roles.Contains(
                        "Stakeholder",
                        StringComparer.Ordinal))
                {
                    Invalidate(key, session);
                    return null;
                }

                session.LastValidatedAtUtc = DateTimeOffset.UtcNow;
            }

            return session.AccessToken;
        }
        finally
        {
            session.Gate.Release();
        }
    }

    public async Task LogoutAsync(
        string? key,
        AuthApiClient api)
    {
        var session = Find(key);

        if (session is null || string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        // Complete logout even if the browser disconnects.
        await session.Gate.WaitAsync();

        try
        {
            if (!IsAlive(session))
            {
                return;
            }

            if (await RefreshIfNeededAsync(key, session, api))
            {
                await api.LogoutAsync(
                    session.AccessToken,
                    CancellationToken.None);
            }
        }
        catch (Exception exception) when (
            exception is HttpRequestException
                or OperationCanceledException
                or JsonException)
        {
            logger.LogWarning(
                "API logout could not be confirmed. " +
                "The local web session will be removed.");
        }
        finally
        {
            Invalidate(key, session);
            session.Gate.Release();
        }
    }

    private async Task<bool> RefreshIfNeededAsync(
        string key,
        WebSession session,
        AuthApiClient api)
    {
        if (session.AccessExpiresAtUtc >
            DateTimeOffset.UtcNow.Add(RefreshBeforeExpiry))
        {
            return true;
        }

        try
        {
            var requestStartedAt = DateTimeOffset.UtcNow;

            // Do not cancel a refresh merely because a tab closes.
            // The API may already have consumed the old refresh token.
            var refreshed = await api.RefreshAsync(
                session.RefreshToken,
                CancellationToken.None);

            if (refreshed is null || !HasValidTokens(refreshed))
            {
                Invalidate(key, session);
                return false;
            }

            // Both tokens are replaced while holding the session lock.
            session.AccessToken = refreshed.AccessToken;
            session.RefreshToken = refreshed.RefreshToken;

            session.AccessExpiresAtUtc = requestStartedAt.AddSeconds(
                refreshed.ExpiresIn - 30);

            session.LastValidatedAtUtc = DateTimeOffset.MinValue;

            if (session.AccessExpiresAtUtc <= DateTimeOffset.UtcNow)
            {
                Invalidate(key, session);
                return false;
            }

            logger.LogInformation(
                "Access token renewed for a web session.");

            return true;
        }
        catch (Exception exception) when (
            exception is HttpRequestException
                or OperationCanceledException
                or JsonException)
        {
            // The refresh may have succeeded at the API even if its
            // response was lost. Never retry the possibly consumed token.
            Invalidate(key, session);

            logger.LogWarning(
                "Token renewal could not be confirmed. " +
                "A new login is required.");

            return false;
        }
    }

    private WebSession? Find(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        return cache.TryGetValue<WebSession>(
            CacheKey(key),
            out var session)
            ? session
            : null;
    }

    private static bool IsAlive(WebSession session)
    {
        return !session.Revoked
            && session.ExpiresAtUtc > DateTimeOffset.UtcNow;
    }

    private static bool HasValidTokens(LoginResponse response)
    {
        return string.Equals(
                response.TokenType,
                "Bearer",
                StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(response.AccessToken)
            && !string.IsNullOrWhiteSpace(response.RefreshToken)
            && response.ExpiresIn > 30
            && GetSessionExpiry(response.SessionExpiresAtUtc)
                > DateTimeOffset.UtcNow;
    }

    private void Invalidate(string key, WebSession session)
    {
        session.Revoked = true;
        session.AccessToken = string.Empty;
        session.RefreshToken = string.Empty;

        cache.Remove(CacheKey(key));
    }

    private static string CacheKey(string key)
    {
        return $"market-web-session:{key}";
    }


    public async Task RemoveAsync(string? key)
    {
        var session = Find(key);

        if (session is null || string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        await session.Gate.WaitAsync();

        try
        {
            Invalidate(key, session);
        }
        finally
        {
            session.Gate.Release();
        }
    }
}