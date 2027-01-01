using Api.Data;
using Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Documents;

public sealed class DocumentRepository(AppDbContext dbContext)
    : IDocumentRepository
{
    public async Task<Document?> GetByIdAsync(
        Guid id, CancellationToken ct = default)
    {
        var tracked = dbContext.Documents.Local.FirstOrDefault(d => d.Id == id);
        if (tracked is not null)
        {
            return tracked;
        }

        // Track only the fields needed for rename and delete. EF updates changed
        // properties only, so the snapshot is never loaded or overwritten.
        var document = await dbContext.Documents
            .AsNoTracking()
            .Where(d => d.Id == id)
            .Select(d => new Document
            {
                Id = d.Id,
                Title = d.Title,
                UpdatedAt = d.UpdatedAt
            })
            .FirstOrDefaultAsync(ct);

        if (document is not null)
        {
            dbContext.Documents.Attach(document);
        }

        return document;
    }

    public async Task<DocumentMetadata?> GetMetadataAsync(
        Guid id, CancellationToken ct = default)
    {
        return await dbContext.Documents
            .AsNoTracking()
            .Where(d => d.Id == id)
            .Select(d => new DocumentMetadata(
                d.Id,
                d.Title,
                d.OwnerId,
                d.Owner.DisplayName,
                d.Visibility,
                d.PublicRole,
                d.CreatedAt,
                d.UpdatedAt))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<DocumentSummaryDto>> GetOwnedAsync(
        Guid userId, CancellationToken ct = default)
    {
        return await dbContext.Documents
            .AsNoTracking()
            .Where(d => d.OwnerId == userId)
            .OrderByDescending(d => d.UpdatedAt)
            .Select(d => new DocumentSummaryDto(
                d.Id,
                d.Title,
                d.UpdatedAt))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SharedDocumentMetadata>> GetSharedAsync(
        Guid userId, CancellationToken ct = default)
    {
        return await dbContext.DocumentPermissions
            .AsNoTracking()
            .Where(p => p.UserId == userId &&
                p.Document.OwnerId != userId)
            .OrderByDescending(p => p.Document.UpdatedAt)
            .Select(p => new SharedDocumentMetadata(
                p.DocumentId,
                p.Document.Title,
                p.Document.Owner.DisplayName,
                p.Role,
                p.Document.Visibility,
                p.Document.PublicRole,
                p.Document.UpdatedAt))
            .ToListAsync(ct);
    }

    public async Task AddAsync(
        Document document, CancellationToken ct = default)
    {
        await dbContext.Documents.AddAsync(document, ct);
    }

    public async Task SaveAsync(CancellationToken ct = default)
    {
        await dbContext.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(
        Document document, CancellationToken ct = default)
    {
        dbContext.Documents.Remove(document);
        await dbContext.SaveChangesAsync(ct);
    }
}
