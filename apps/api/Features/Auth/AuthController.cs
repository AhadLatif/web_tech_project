using System.Net;
using System.Net.Mail;
using System.Text;
using Api.Common;
using Api.Data.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Api.Features.Auth;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IOptions<EmailOptions> emailOptions,
    IOptions<FrontendOptions> frontendOptions,
    ILogger<AuthController> logger,
    IServiceScopeFactory scopeFactory) : ControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var email = request.Email.Trim();

        if (await userManager.FindByEmailAsync(email) is not null)
            return Conflict(new ProblemDetails
            {
                Title = "Email already registered.",
                Status = 409
            });

        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            DisplayName = request.DisplayName.Trim()
        };

        var result = await userManager.CreateAsync(user, request.Password);

        if (!result.Succeeded)
            return BadRequest(new
            {
                errors = result.Errors.Select(e => e.Description)
            });

        var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

        var link = $"{frontendOptions.Value.Origin.TrimEnd('/')}/verify-email?userId={user.Id}&token={Uri.EscapeDataString(encoded)}";

        try
        {
            await SendEmailAsync(
                email,
                "Verify your WEB Tech account",
                $"<p>Hello {WebUtility.HtmlEncode(user.DisplayName)},</p><p>Verify your email by opening <a href=\"{WebUtility.HtmlEncode(link)}\">this link</a>.</p>"
            );
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not send verification email to {Email}", email);
            await userManager.DeleteAsync(user);

            return Problem(
                "Verification email could not be sent. Please try again later.",
                statusCode: 503
            );
        }

        return StatusCode(201, new MessageResponse("Verification email sent."));
    }

    [HttpPost("verify-email")]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyEmail(VerifyEmailRequest request)
    {
        if (!Guid.TryParse(request.UserId, out var id))
            return BadRequest();

        var user = await userManager.FindByIdAsync(id.ToString());

        if (user is null)
            return BadRequest();

        if (user.EmailConfirmed)
            return Ok(new MessageResponse("Email already verified."));

        string token;

        try
        {
            token = Encoding.UTF8.GetString(
                WebEncoders.Base64UrlDecode(request.Token)
            );
        }
        catch (FormatException)
        {
            return BadRequest();
        }
        catch (ArgumentException)
        {
            return BadRequest();
        }

        var result = await userManager.ConfirmEmailAsync(user, token);

        if (result.Succeeded)
            return Ok(new MessageResponse("Email verified."));

        if (result.Errors.Any(e => e.Code == "ConcurrencyFailure"))
        {
            using var scope = scopeFactory.CreateScope();

            var freshUserManager = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();

            var freshUser = await freshUserManager.FindByIdAsync(id.ToString());

            if (freshUser?.EmailConfirmed == true)
                return Ok(new MessageResponse("Email verified."));
        }

        return BadRequest(new
        {
            errors = result.Errors.Select(e => e.Description)
        });
    }

    [HttpPost("resend-verification")]
    [AllowAnonymous]
    public async Task<IActionResult> ResendVerification(ResendVerificationRequest request)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());

        if (user is not null && !user.EmailConfirmed)
        {
            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

            var link = $"{frontendOptions.Value.Origin.TrimEnd('/')}/verify-email?userId={user.Id}&token={Uri.EscapeDataString(encoded)}";

            await SendEmailAsync(
                user.Email!,
                "Verify your WEB Tech account",
                $"<p>Verify your email by opening <a href=\"{WebUtility.HtmlEncode(link)}\">this link</a>.</p>"
            );
        }

        return Ok(new MessageResponse(
            "If an unverified account exists, a link was sent."
        ));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());

        if (user is null)
            return Unauthorized();

        if (!user.EmailConfirmed)
            return StatusCode(
                403,
                new MessageResponse("Please verify your email first.")
            );

        var result = await signInManager.PasswordSignInAsync(
            user,
            request.Password,
            request.RememberMe,
            lockoutOnFailure: true
        );

        if (!result.Succeeded)
            return Unauthorized();

        return Ok(ToDto(user));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return NoContent();
    }

    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        if (User.Identity?.IsAuthenticated != true)
            return Unauthorized();

        var user = await userManager.GetUserAsync(User);

        return user is null
            ? Unauthorized()
            : Ok(ToDto(user));
    }

    [HttpGet("google/login")]
    [AllowAnonymous]
    public IActionResult GoogleLogin([FromQuery] string? returnUrl = "/")
    {
        var callback = Url.Action(
            nameof(GoogleCallback),
            values: new { returnUrl }
        );

        var properties =
            signInManager.ConfigureExternalAuthenticationProperties(
                "Google",
                callback!
            );

        return Challenge(properties, "Google");
    }

    [HttpGet("google/callback")]
    [AllowAnonymous]
    public async Task<IActionResult> GoogleCallback(
        [FromQuery] string? returnUrl = "/")
    {
        var info = await signInManager.GetExternalLoginInfoAsync();

        if (info is null)
            return Unauthorized();

        var result = await signInManager.ExternalLoginSignInAsync(
            info.LoginProvider,
            info.ProviderKey,
            isPersistent: true
        );

        ApplicationUser? user = null;

        if (!result.Succeeded)
        {
            var email = info.Principal
                .FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;

            if (string.IsNullOrWhiteSpace(email))
                return BadRequest("Google did not provide an email.");

            user = await userManager.FindByEmailAsync(email);

            if (user is null)
            {
                user = new ApplicationUser
                {
                    Id = Guid.CreateVersion7(),
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    DisplayName = info.Principal
                        .FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value ?? email
                };

                var created = await userManager.CreateAsync(user);

                if (!created.Succeeded)
                    return BadRequest(new
                    {
                        errors = created.Errors.Select(e => e.Description)
                    });
            }

            var linked = await userManager.AddLoginAsync(user, info);

            if (!linked.Succeeded)
                return BadRequest(new
                {
                    errors = linked.Errors.Select(e => e.Description)
                });

            await signInManager.SignInAsync(user, isPersistent: true);
        }

        var safeReturn = Url.IsLocalUrl(returnUrl) ? returnUrl! : "/";

        return Redirect(
            $"{frontendOptions.Value.Origin.TrimEnd('/')}{safeReturn}"
        );
    }

    private UserDto ToDto(ApplicationUser user) =>
        new(user.Id, user.Email!, user.DisplayName, user.AvatarUrl);

    private async Task SendEmailAsync(string to, string subject, string html)
    {
        var options = emailOptions.Value;

        using var message = new MailMessage(
            options.FromAddress,
            to,
            subject,
            html
        )
        {
            IsBodyHtml = true
        };

        using var client = new SmtpClient(
            options.SmtpHost,
            options.SmtpPort
        )
        {
            EnableSsl = options.UseSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network
        };

        if (!string.IsNullOrWhiteSpace(options.Username))
        {
            client.Credentials = new NetworkCredential(
                options.Username,
                options.Password
            );
        }

        await client.SendMailAsync(message);
    }
}
