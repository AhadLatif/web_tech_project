using System.Security.Claims;
using System.Text;
using Api.Common;
using Api.Data.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Api.Features.Auth;

public sealed class EmailDeliveryException(string message, Exception innerException)
    : Exception(message, innerException);

public sealed partial class AuthService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IEmailSender emailSender,
    IOptions<FrontendOptions> frontendOptions,
    IAuthenticationSchemeProvider schemeProvider,
    IHttpContextAccessor httpContextAccessor,
    ILogger<AuthService> logger) : IAuthService
{
    public async Task<UserDto?> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await userManager.FindByEmailAsync(email);

        if (user is null)
        {
            return null;
        }

        // Ensure older accounts also participate in the configured lockout policy.
        if (!await userManager.GetLockoutEnabledAsync(user))
        {
            var lockoutEnabled = await userManager.SetLockoutEnabledAsync(user, true);

            if (!lockoutEnabled.Succeeded)
            {
                logger.LogWarning(
                    "Could not enable account lockout for user {UserId}",
                    user.Id);
                return null;
            }
        }

        // Enforce an existing lockout before doing another expensive password hash.
        if (await userManager.IsLockedOutAsync(user))
        {
            return null;
        }

        var passwordIsValid = await userManager.CheckPasswordAsync(
            user,
            request.Password);

        if (!passwordIsValid)
        {
            await userManager.AccessFailedAsync(user);
            return null;
        }

        if (!user.EmailConfirmed)
        {
            throw new ForbiddenException("Please verify your email first.");
        }

        await userManager.ResetAccessFailedCountAsync(user);

        await signInManager.SignInAsync(user, isPersistent: false);

        return ToDto(user);
    }

    public async Task LogoutAsync()
    {
        await signInManager.SignOutAsync();
    }

    public async Task<UserDto?> GetCurrentUserAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var user = await userManager.GetUserAsync(principal);

        return user is null ? null : ToDto(user);
    }

    private async Task CleanupUnverifiedUserAsync(ApplicationUser user)
    {
        try
        {
            var result = await userManager.DeleteAsync(user);

            if (!result.Succeeded)
            {
                logger.LogError(
                    "Failed to clean up unverified user {UserId}: {Errors}",
                    user.Id,
                    string.Join("; ", result.Errors.Select(error => error.Description)));
            }
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Unexpected error while cleaning up unverified user {UserId}",
                user.Id);
        }
    }

    private string BuildVerificationLink(Guid userId, string token)
    {
        var encodedToken = WebEncoders.Base64UrlEncode(
            Encoding.UTF8.GetBytes(token));

        return $"{frontendOptions.Value.Origin.TrimEnd('/')}/verify-email" +
               $"?userId={userId}&token={Uri.EscapeDataString(encodedToken)}";
    }

    private static string GetSafeReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl))
        {
            return "/dashboard";
        }

        if (!returnUrl.StartsWith('/') ||
            returnUrl.StartsWith("//", StringComparison.Ordinal) ||
            returnUrl.StartsWith("/\\", StringComparison.Ordinal) ||
            returnUrl.Any(char.IsControl))
        {
            return "/dashboard";
        }

        return returnUrl;
    }

    private static UserDto ToDto(ApplicationUser user)
    {
        return new UserDto(
            user.Id,
            user.Email!,
            user.DisplayName,
            user.AvatarUrl);
    }

    private static string GetFieldName(string errorCode)
    {
        if (errorCode.StartsWith("Password", StringComparison.Ordinal))
        {
            return "password";
        }

        if (errorCode.Contains("Email", StringComparison.Ordinal) ||
            errorCode.Contains("UserName", StringComparison.Ordinal))
        {
            return "email";
        }

        return "request";
    }

    private static DomainValidationException CreateValidationException(
        IEnumerable<IdentityError> identityErrors)
    {
        var errors = identityErrors
            .GroupBy(error => GetFieldName(error.Code))
            .ToDictionary(
                group => group.Key,
                group => group.Select(error => error.Description).ToArray());

        return new DomainValidationException(
            "Registration validation failed.",
            errors);
    }
}
