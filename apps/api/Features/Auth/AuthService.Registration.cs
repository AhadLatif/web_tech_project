using System.Text;
using Api.Common;
using Api.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace Api.Features.Auth;

public sealed partial class AuthService
{
    public async Task<MessageResponse> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var displayName = request.DisplayName.Trim();

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            throw new ConflictException("Email already registered.");
        }

        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            DisplayName = displayName,
            LockoutEnabled = true
        };

        var result = await userManager.CreateAsync(user, request.Password);

        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
            {
                throw new ConflictException("Email already registered.");
            }

            throw CreateValidationException(result.Errors);
        }

        try
        {
            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            var link = BuildVerificationLink(user.Id, token);

            var html = $"""
                <p>Hello {System.Net.WebUtility.HtmlEncode(displayName)},</p>
                <p>Verify your email by opening
                <a href="{System.Net.WebUtility.HtmlEncode(link)}">this link</a>.</p>
                """;

            await emailSender.SendAsync(
                email,
                displayName,
                "Verify your WEB Tech account",
                html,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await CleanupUnverifiedUserAsync(user);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Verification email delivery failed for user {UserId}",
                user.Id);

            await CleanupUnverifiedUserAsync(user);

            throw new EmailDeliveryException(
                "Verification email could not be sent. Please try again later.",
                ex);
        }

        return new MessageResponse("Verification email sent.");
    }

    public async Task<MessageResponse> VerifyEmailAsync(
        VerifyEmailRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.UserId, out var userId))
        {
            throw new DomainValidationException("Invalid verification link.");
        }

        var user = await userManager.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            throw new DomainValidationException(
                "Invalid or expired verification link.");
        }

        if (user.EmailConfirmed)
        {
            return new MessageResponse("Email already verified.");
        }

        string token;

        try
        {
            token = Encoding.UTF8.GetString(
                WebEncoders.Base64UrlDecode(request.Token));
        }
        catch (FormatException)
        {
            throw new DomainValidationException("Invalid verification token.");
        }
        catch (ArgumentException)
        {
            throw new DomainValidationException("Invalid verification token.");
        }

        var result = await userManager.ConfirmEmailAsync(user, token);

        if (result.Succeeded)
        {
            return new MessageResponse("Email verified.");
        }

        if (result.Errors.Any(error => error.Code == "ConcurrencyFailure"))
        {
            var updatedUser = await userManager.FindByIdAsync(userId.ToString());

            if (updatedUser?.EmailConfirmed == true)
            {
                return new MessageResponse("Email verified.");
            }
        }

        throw new DomainValidationException(
            "Invalid or expired verification link.");
    }

    public async Task<MessageResponse> ResendVerificationAsync(
        ResendVerificationRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await userManager.FindByEmailAsync(email);

        if (user is null || user.EmailConfirmed)
        {
            return new MessageResponse(
                "If an unverified account exists, a link was sent.");
        }

        try
        {
            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            var link = BuildVerificationLink(user.Id, token);

            var html = $"""
                <p>Hello {System.Net.WebUtility.HtmlEncode(user.DisplayName)},</p>
                <p>Verify your email by opening
                <a href="{System.Net.WebUtility.HtmlEncode(link)}">this link</a>.</p>
                """;

            await emailSender.SendAsync(
                user.Email!,
                user.DisplayName,
                "Verify your WEB Tech account",
                html,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Resending verification email failed for user {UserId}",
                user.Id);
        }

        return new MessageResponse(
            "If an unverified account exists, a link was sent.");
    }
}
