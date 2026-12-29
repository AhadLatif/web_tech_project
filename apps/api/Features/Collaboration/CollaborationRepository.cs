using Api.Common;
using Api.Data;
using Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Collaboration;

public sealed class CollaborationRepository(AppDbContext db) : ICollaborationRepository
{
    public async Task<DocumentState?> LoadAsync(Guid documentId, CancellationToken ct = default)
    {
        // Read the snapshot and its remaining edits in one consistent database statement.
        var state = await db.Documents
            .AsNoTracking()
            .AsSingleQuery()
            .Where(d => d.Id == documentId)
            .Select(d => new
            {
                d.YjsSnapshot,
                d.SnapshotSeq,
                Updates = d.Updates
                    .Where(u => u.Id > d.SnapshotSeq)
                    .OrderBy(u => u.Id)
                    .Select(u => new { u.Id, u.UpdateData })
                    .ToList()
            })
            .SingleOrDefaultAsync(ct);

        if (state is null)
        {
            return null;
        }

        return new DocumentState(
            state.YjsSnapshot,
            state.Updates.Select(u => u.UpdateData).ToArray(),
            state.Updates.LastOrDefault()?.Id ?? state.SnapshotSeq);
    }

    public async Task<long> AppendAsync(
        Guid documentId, Guid? actorUserId, byte[] update, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (update.Length is 0 or > 256 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(update), "Expected 1 to 262144 bytes.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Lock this document before allocating a sequence ID so concurrent edits
        // cannot commit out of sequence. Roll back the timestamp if insertion fails.
        var affected = await db.Documents
            .Where(d => d.Id == documentId)
            .ExecuteUpdateAsync(set => set.SetProperty(d => d.UpdatedAt, DateTimeOffset.UtcNow), ct);

        if (affected == 0)
        {
            throw new NotFoundException("Document not found.");
        }

        var entry = new DocumentUpdate
        {
            DocumentId = documentId,
            ActorUserId = actorUserId,
            UpdateData = update
        };
        db.DocumentUpdates.Add(entry);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return entry.Id;
    }
}
