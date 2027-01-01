using System.ComponentModel.DataAnnotations;

namespace Api.Features.Auth;

public sealed record RegisterRequest(
    [param: Required, StringLength(100, MinimumLength = 2)] string DisplayName,
    [param: Required, EmailAddress, StringLength(254)] string Email,
    [param: Required, MinLength(8), StringLength(128)] string Password);

public sealed record VerifyEmailRequest(
    [param: Required] string UserId,
    [param: Required] string Token);

public sealed record ResendVerificationRequest(
    [param: Required, EmailAddress] string Email);

public sealed record LoginRequest(
    [param: Required, EmailAddress] string Email,
    [param: Required] string Password,
    bool RememberMe = false);

public sealed record UserDto(Guid Id, string Email, string DisplayName, string? AvatarUrl);

public sealed record MessageResponse(string Message);
