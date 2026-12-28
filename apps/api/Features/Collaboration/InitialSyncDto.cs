namespace Api.Features.Collaboration;

/// <summary>
/// Contains the document state and user information
/// returned when a client joins a document.
/// </summary>
public sealed record InitialSyncDto(
    byte[]? Snapshot,
    byte[][] Updates,
    long LatestSeq,
    string EffectiveRole,
    string DisplayName
);
