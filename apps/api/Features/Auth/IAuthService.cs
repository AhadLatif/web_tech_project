using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;

namespace Api.Features.Auth;

public interface IAuthService
{
    Task<MessageResponse> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken);

    Task<MessageResponse> VerifyEmailAsync(
        VerifyEmailRequest request,
        CancellationToken cancellationToken);

    Task<MessageResponse> ResendVerificationAsync(
        ResendVerificationRequest request,
        CancellationToken cancellationToken);

    Task<UserDto?> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken);

    Task LogoutAsync();

    Task<UserDto?> GetCurrentUserAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken);

    Task<AuthenticationProperties?> CreateGoogleChallengeAsync(
        string callbackUrl,
        string? returnUrl,
        CancellationToken cancellationToken);

    Task<string> HandleGoogleCallbackAsync(
        string? returnUrl,
        CancellationToken cancellationToken);
}
