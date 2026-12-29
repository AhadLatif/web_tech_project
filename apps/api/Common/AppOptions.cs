using System.ComponentModel.DataAnnotations;

namespace Api.Common;

// Strongly typed configuration sections bound and validated at startup.
// Properties use `init` so configuration stays immutable for the lifetime of the process.
public sealed class FrontendOptions
{
    public const string SectionName = "Frontend";

    [Required]
    [Url]
    public string Origin { get; init; } = "http://localhost:5173";
}

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    [Required]
    public string SmtpHost { get; init; } = "localhost";

    [Range(1, 65535)]
    public int SmtpPort { get; init; } = 1025;

    [Required]
    [EmailAddress]
    public string FromAddress { get; init; } = "no-reply@webtech.local";

    [Required]
    public string FromName { get; init; } = "WEB Tech Project";

    public string? Username { get; init; }
    public string? Password { get; init; }
    public bool UseSsl { get; init; }
}

// Google SSO is optional in local development (both empty = disabled),
// but configuring only one half is treated as a startup configuration error.
public sealed class GoogleAuthOptions : IValidatableObject
{
    public const string SectionName = "GoogleAuth";

    public string ClientId { get; init; } = string.Empty;
    public string ClientSecret { get; init; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var hasClientId = !string.IsNullOrWhiteSpace(ClientId);
        var hasClientSecret = !string.IsNullOrWhiteSpace(ClientSecret);

        if (hasClientId != hasClientSecret)
        {
            yield return new ValidationResult(
                "Both GoogleAuth:ClientId and GoogleAuth:ClientSecret must be configured together.",
                [nameof(ClientId), nameof(ClientSecret)]);
        }
    }
}

