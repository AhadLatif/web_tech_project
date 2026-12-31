using System.ComponentModel.DataAnnotations;

namespace Api.Features.Documents;

public sealed record CreateDocumentRequest
{
    [StringLength(200)]
    public string? Title { get; init; }
}

public sealed record RenameDocumentRequest
{
    [Required]
    [StringLength(200)]
    public string Title { get; init; } = string.Empty;
}

public sealed record DocumentDetailDto(
    Guid Id,
    string Title,
    Guid OwnerId,
    string OwnerName,
    string EffectiveRole,
    string Visibility,
    string PublicRole,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record DocumentSummaryDto(
    Guid Id,
    string Title,
    DateTimeOffset UpdatedAt);

public sealed record SharedDocumentSummaryDto(
    Guid Id,
    string Title,
    string OwnerName,
    string EffectiveRole,
    DateTimeOffset UpdatedAt);
