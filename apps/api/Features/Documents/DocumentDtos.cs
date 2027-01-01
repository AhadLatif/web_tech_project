namespace Api.Features.Documents;

public sealed record CreateDocumentRequest
{
    public string? Title { get; init; }
}

public sealed record RenameDocumentRequest
{
    public string? Title { get; init; }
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
