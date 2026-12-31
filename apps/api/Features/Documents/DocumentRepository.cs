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
        return await dbContext.Documents
            .Include(d => d.Owner)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
    }

    public async Task<IReadOnlyList<Document>> GetOwnedAsync(
        Guid userId, CancellationToken ct = default)
    {
        return await dbContext.Documents
            .AsNoTracking()
            .Where(d => d.OwnerId == userId)
            .OrderByDescending(d => d.UpdatedAt)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Document>> GetSharedAsync(
        Guid userId, CancellationToken ct = default)
    {
        return await dbContext.Documents
            .AsNoTracking()
            .Include(d => d.Owner)
            .Where(d => d.OwnerId != userId &&
                d.Permissions.Any(p => p.UserId == userId))
            .OrderByDescending(d => d.UpdatedAt)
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
