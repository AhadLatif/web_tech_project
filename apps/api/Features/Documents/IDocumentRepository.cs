using Api.Data.Entities;

namespace Api.Features.Documents;

public sealed record DocumentMetadata(
    Guid Id,
    string Title,
    Guid OwnerId,
    string OwnerName,
    DocumentVisibility Visibility,
    DocumentRole PublicRole,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record SharedDocumentMetadata(
    Guid Id,
    string Title,
    string OwnerName,
    DocumentRole Role,
    DocumentVisibility Visibility,
    DocumentRole PublicRole,
    DateTimeOffset UpdatedAt);

public interface IDocumentRepository
{
    Task<Document?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<DocumentMetadata?> GetMetadataAsync(
        Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<DocumentSummaryDto>> GetOwnedAsync(
        Guid userId, CancellationToken ct = default);

    Task<IReadOnlyList<SharedDocumentMetadata>> GetSharedAsync(
        Guid userId, CancellationToken ct = default);

    Task AddAsync(Document document, CancellationToken ct = default);

    Task SaveAsync(CancellationToken ct = default);

    Task DeleteAsync(Document document, CancellationToken ct = default);
}
