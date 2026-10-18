namespace MarketApp.Web.Models.Authentication;

public sealed record LoginRequest(
    string UserName,
    string Password);

public sealed record LoginResponse(
    string TokenType,
    string AccessToken,
    int ExpiresIn,
    string RefreshToken,
    DateTime SessionExpiresAtUtc);

public sealed record CurrentUserResponse(
    Guid UserId,
    string UserName,
    Guid SessionId,
    string[] Roles);

public sealed record UserProfileResponse(
    Guid Id,
    string? FullName);

public sealed record RefreshRequest(string RefreshToken);