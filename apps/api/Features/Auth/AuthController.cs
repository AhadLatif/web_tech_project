using Api.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Api.Features.Auth;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    IAuthService authService,
    IOptions<FrontendOptions> frontendOptions) : ControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("register")]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Register(
        RegisterRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await authService.RegisterAsync(
                request,
                cancellationToken);

            return StatusCode(StatusCodes.Status201Created, response);
        }
        catch (EmailDeliveryException)
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Email service unavailable",
                detail: "Verification email could not be sent. Please try again later.");
        }
    }

    [HttpPost("verify-email")]
    [AllowAnonymous]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> VerifyEmail(
        VerifyEmailRequest request,
        CancellationToken cancellationToken)
    {
        var response = await authService.VerifyEmailAsync(
            request,
            cancellationToken);

        return Ok(response);
    }

    [HttpPost("resend-verification")]
    [AllowAnonymous]
    [EnableRateLimiting("resend-verification")]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ResendVerification(
        ResendVerificationRequest request,
        CancellationToken cancellationToken)
    {
        var response = await authService.ResendVerificationAsync(
            request,
            cancellationToken);

        return Ok(response);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Login(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        var user = await authService.LoginAsync(
            request,
            cancellationToken);

        if (user is null)
        {
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid email or password.");
        }

        return Ok(user);
    }

    [HttpPost("logout")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        // This cookie-authenticated endpoint is browser-only. Require both the
        // configured SPA Origin and the non-simple XHR header to mitigate CSRF.
        var expectedOrigin = frontendOptions.Value.Origin.TrimEnd('/');
        var requestOrigin = Request.Headers["Origin"].ToString().TrimEnd('/');
        var requestedWith = Request.Headers["X-Requested-With"].ToString();

        if (!string.Equals(requestOrigin, expectedOrigin, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(requestedWith, "XMLHttpRequest", StringComparison.Ordinal))
        {
            return Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Forbidden",
                detail: "The logout request did not originate from the configured frontend.");
        }

        await authService.LogoutAsync();

        return NoContent();
    }

    [HttpGet("me")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Me(
        CancellationToken cancellationToken)
    {
        var user = await authService.GetCurrentUserAsync(
            User,
            cancellationToken);

        if (user is null)
        {
            return Unauthorized();
        }

        return Ok(user);
    }

    [HttpGet("google/login")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GoogleLogin(
        [FromQuery] string? returnUrl = "/dashboard",
        CancellationToken cancellationToken = default)
    {
        var callbackUrl = Url.Action(
            nameof(GoogleCallback),
            values: new { returnUrl });

        if (string.IsNullOrWhiteSpace(callbackUrl))
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Service Unavailable",
                detail: "Google sign-in is not configured.");
        }

        var properties = await authService.CreateGoogleChallengeAsync(
            callbackUrl,
            returnUrl,
            cancellationToken);

        if (properties is null)
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Service Unavailable",
                detail: "Google sign-in is not configured.");
        }

        return Challenge(properties, "Google");
    }

    [HttpGet("google/callback")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status302Found)]
    public async Task<IActionResult> GoogleCallback(
        [FromQuery] string? returnUrl = "/dashboard",
        CancellationToken cancellationToken = default)
    {
        var redirectUrl = await authService.HandleGoogleCallbackAsync(
            returnUrl,
            cancellationToken);

        return Redirect(redirectUrl);
    }
}
