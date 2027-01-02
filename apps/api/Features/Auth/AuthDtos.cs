using System.ComponentModel.DataAnnotations;

namespace Api.Features.Auth;

public sealed record RegisterRequest(
    [param: Required, StringLength(100, MinimumLength = 1)]
    string DisplayName,

    [param: Required, EmailAddress, StringLength(254)]
    string Email,

    [param: Required, MinLength(8), StringLength(128)]
    string Password);

public sealed record VerifyEmailRequest(
    [param: Required, StringLength(36, MinimumLength = 32)]
    string UserId,

    [param: Required, StringLength(4096)]
    string Token);

public sealed record ResendVerificationRequest(
    [param: Required, EmailAddress, StringLength(254)]
    string Email);

public sealed record LoginRequest(
    [param: Required, EmailAddress, StringLength(254)]
    string Email,

    [param: Required, StringLength(128)]
    string Password);

public sealed record UserDto(
    Guid Id,
    string Email,
    string DisplayName,
    string? AvatarUrl);

public sealed record MessageResponse(string Message);
