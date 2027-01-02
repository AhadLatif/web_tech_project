using System.Security.Claims;
using Api.Data.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;

namespace Api.Features.Auth;

public sealed partial class AuthService
{
    private const string GoogleScheme = "Google";

    public async Task<AuthenticationProperties?> CreateGoogleChallengeAsync(
        string callbackUrl,
        string? returnUrl,
        CancellationToken cancellationToken)
    {
        var scheme = await schemeProvider.GetSchemeAsync(GoogleScheme);

        if (scheme is null)
        {
            return null;
        }

        var safeReturnUrl = GetSafeReturnUrl(returnUrl);

        var properties = signInManager.ConfigureExternalAuthenticationProperties(
            GoogleScheme,
            callbackUrl);

        properties.Items["returnUrl"] = safeReturnUrl;

        return properties;
    }

    public async Task<string> HandleGoogleCallbackAsync(
        string? returnUrl,
        CancellationToken cancellationToken)
    {
        var frontendOrigin = frontendOptions.Value.Origin.TrimEnd('/');
        var safeReturnUrl = GetSafeReturnUrl(returnUrl);

        try
        {
            var info = await signInManager.GetExternalLoginInfoAsync();

            if (info is null)
            {
                logger.LogWarning("Google external login info was not available.");

                return $"{frontendOrigin}/login?error=google_auth_failed";
            }

            if (!IsGoogleEmailVerified(info.Principal))
            {
                logger.LogWarning("Google email verification check failed.");

                return $"{frontendOrigin}/login?error=google_auth_failed";
            }

            var result = await signInManager.ExternalLoginSignInAsync(
                info.LoginProvider,
                info.ProviderKey,
                isPersistent: false,
                bypassTwoFactor: true);

            if (result.Succeeded)
            {
                return $"{frontendOrigin}{safeReturnUrl}";
            }

            if (result.IsLockedOut)
            {
                return $"{frontendOrigin}/login?error=google_auth_failed";
            }

            var email = info.Principal.FindFirstValue(ClaimTypes.Email);

            if (string.IsNullOrWhiteSpace(email))
            {
                return $"{frontendOrigin}/login?error=google_auth_failed";
            }

            email = email.Trim().ToLowerInvariant();

            var user = await userManager.FindByEmailAsync(email);

            if (user is null)
            {
                var displayName = GetGoogleDisplayName(info.Principal, email);

                user = new ApplicationUser
                {
                    Id = Guid.CreateVersion7(),
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    DisplayName = displayName,
                    AvatarUrl = GetGoogleAvatarUrl(info.Principal),
                    LockoutEnabled = true
                };

                var createResult = await userManager.CreateAsync(user);

                if (!createResult.Succeeded)
                {
                    return $"{frontendOrigin}/login?error=google_auth_failed";
                }
            }
            else if (await userManager.IsLockedOutAsync(user))
            {
                return $"{frontendOrigin}/login?error=google_auth_failed";
            }
            else if (!user.EmailConfirmed)
            {
                if (await userManager.HasPasswordAsync(user))
                {
                    var removePasswordResult =
                        await userManager.RemovePasswordAsync(user);

                    if (!removePasswordResult.Succeeded)
                    {
                        return $"{frontendOrigin}/login?error=google_auth_failed";
                    }
                }

                var stampResult = await userManager.UpdateSecurityStampAsync(user);

                if (!stampResult.Succeeded)
                {
                    return $"{frontendOrigin}/login?error=google_auth_failed";
                }

                user.EmailConfirmed = true;

                var updateResult = await userManager.UpdateAsync(user);

                if (!updateResult.Succeeded)
                {
                    return $"{frontendOrigin}/login?error=google_auth_failed";
                }
            }

            var logins = await userManager.GetLoginsAsync(user);

            if (!logins.Any(login =>
                    login.LoginProvider == info.LoginProvider &&
                    login.ProviderKey == info.ProviderKey))
            {
                var linkedResult = await userManager.AddLoginAsync(user, info);

                if (!linkedResult.Succeeded)
                {
                    logger.LogWarning(
                        "Could not link Google login for user {UserId}",
                        user.Id);

                    return $"{frontendOrigin}/login?error=google_auth_failed";
                }
            }

            await signInManager.SignInAsync(user, isPersistent: false);

            return $"{frontendOrigin}{safeReturnUrl}";
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Google authentication callback failed");

            return $"{frontendOrigin}/login?error=google_auth_failed";
        }
        finally
        {
            var context = httpContextAccessor.HttpContext;

            if (context is not null)
            {
                await context.SignOutAsync(
                    IdentityConstants.ExternalScheme);
            }
        }
    }

    private static bool IsGoogleEmailVerified(ClaimsPrincipal principal)
    {
        var verifiedClaim = principal.FindFirst("email_verified")?.Value
            ?? principal.FindFirst("verified_email")?.Value;

        return string.Equals(
            verifiedClaim,
            "true",
            StringComparison.OrdinalIgnoreCase);
    }

    private static string GetGoogleDisplayName(ClaimsPrincipal principal, string email)
    {
        var name = principal.FindFirstValue(ClaimTypes.Name)?.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            // Never expose the full email address as a display name.
            name = email.Split('@')[0];
        }

        return name.Length > 100 ? name[..100] : name;
    }

    private static string? GetGoogleAvatarUrl(ClaimsPrincipal principal)
    {
        var picture = principal.FindFirstValue("picture");

        // The AvatarUrl column holds at most 500 characters.
        return picture is { Length: <= 500 } &&
               Uri.TryCreate(picture, UriKind.Absolute, out var uri) &&
               uri.Scheme == Uri.UriSchemeHttps
            ? picture
            : null;
    }
}
