using System.ComponentModel.DataAnnotations;

namespace Api.Features.Sharing;

// DTOs are C# records matching docs/api-contract.md so EF Core entities
// (such as ApplicationUser with password hashes) are never serialized directly.

public sealed record PermissionDto(
    Guid UserId,
    string Email,
    string DisplayName,
    string? AvatarUrl,
    string Role,
    DateTimeOffset CreatedAt);

public sealed record SharingSettingsDto(
    string Visibility,
    string PublicRole,
    IReadOnlyList<PermissionDto> Permissions);

public sealed record VisibilityResponseDto(
    string Visibility,
    string PublicRole);

public sealed record UpdateVisibilityRequest
{
    [Required]
    public string Visibility { get; init; } = string.Empty;

    [Required]
    public string PublicRole { get; init; } = string.Empty;
}

public sealed record UpsertPermissionRequest
{
    [Required]
    [EmailAddress]
    public string Email { get; init; } = string.Empty;

    [Required]
    public string Role { get; init; } = string.Empty;
}

