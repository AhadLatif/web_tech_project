using Api.Data.Entities;

namespace Api.Features.Documents;

public interface IDocumentRepository
{
    Task<Document?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<Document>> GetOwnedAsync(
        Guid userId, CancellationToken ct = default);

    Task<IReadOnlyList<Document>> GetSharedAsync(
        Guid userId, CancellationToken ct = default);

    Task AddAsync(Document document, CancellationToken ct = default);

    Task SaveAsync(CancellationToken ct = default);

    Task DeleteAsync(Document document, CancellationToken ct = default);
}
