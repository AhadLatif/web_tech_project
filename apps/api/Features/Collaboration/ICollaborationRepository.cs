namespace Api.Features.Collaboration;

// The hub adds the caller's role and display name when constructing InitialSyncDto.
public sealed record DocumentState(byte[]? Snapshot, byte[][] Updates, long LatestSeq);

/// <summary>Data access only. The caller must check permissions on every operation.</summary>
public interface ICollaborationRepository
{
    Task<DocumentState?> LoadAsync(Guid documentId, CancellationToken ct = default);

    Task<long> AppendAsync(
        Guid documentId, Guid? actorUserId, byte[] update, CancellationToken ct = default);

    Task<bool> SaveSnapshotAsync(
        Guid documentId, byte[] snapshot, long upToSeq, CancellationToken ct = default);

    Task<string?> GetUserDisplayNameAsync(Guid userId, CancellationToken ct = default);
}
