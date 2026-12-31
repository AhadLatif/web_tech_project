using Api.Common;
using Api.Data;
using Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Collaboration;

public sealed class CollaborationRepository(AppDbContext db) : ICollaborationRepository
{
    public const int MaxUpdateBytes = 256 * 1024;
    public const int MaxSnapshotBytes = 1024 * 1024;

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
        if (update.Length is 0 or > MaxUpdateBytes)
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

    public async Task<bool> SaveSnapshotAsync(
        Guid documentId, byte[] snapshot, long upToSeq, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Length is 0 or > MaxSnapshotBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(snapshot), "Expected 1 to 1048576 bytes.");
        }

        if (upToSeq < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(upToSeq), "Snapshot sequence cannot be negative.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Lock the document row first (matching AppendAsync's lock order) so concurrent writes
        // and snapshot compactions serialize cleanly without deadlocks or sequence gaps.
        var affected = await db.Documents
            .Where(d => d.Id == documentId)
            .ExecuteUpdateAsync(set => set.SetProperty(d => d.SnapshotSeq, d => d.SnapshotSeq), ct);

        if (affected == 0)
        {
            throw new NotFoundException("Document not found.");
        }

        var state = await db.Documents
            .AsNoTracking()
            .Where(d => d.Id == documentId)
            .Select(d => new
            {
                d.SnapshotSeq,
                MaxUpdateSeq = d.Updates.Max(u => (long?)u.Id)
            })
            .SingleAsync(ct);

        // Prevent a buggy or malicious client from advancing snapshot_seq past persisted updates,
        // which would cause LoadAsync (u.Id > d.SnapshotSeq) to skip future real edits.
        var latestKnownSeq = Math.Max(state.SnapshotSeq, state.MaxUpdateSeq ?? 0L);
        if (upToSeq > latestKnownSeq)
        {
            throw new ArgumentOutOfRangeException(
                nameof(upToSeq),
                "Snapshot sequence cannot exceed the latest persisted update sequence.");
        }

        // If a newer or equal snapshot already committed concurrently, skip safely instead of rolling back.
        if (upToSeq <= state.SnapshotSeq)
        {
            await transaction.CommitAsync(ct);
            return false;
        }

        await db.Documents
            .Where(d => d.Id == documentId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(d => d.YjsSnapshot, snapshot)
                .SetProperty(d => d.SnapshotSeq, upToSeq), ct);

        await db.DocumentUpdates
            .Where(u => u.DocumentId == documentId && u.Id <= upToSeq)
            .ExecuteDeleteAsync(ct);

        await transaction.CommitAsync(ct);
        return true;
    }

    public Task<string?> GetUserDisplayNameAsync(Guid userId, CancellationToken ct = default) =>
        db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.DisplayName)
            .SingleOrDefaultAsync(ct);
}
