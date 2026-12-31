using Api.Data.Entities;

namespace Api.Features.Collaboration;

// Snapshot of one live SignalR connection joined to a document.
public sealed record TrackedDocumentConnection(
    string ConnectionId,
    Guid? UserId,
    EffectiveRole Role);

// Thread-safe in-memory attendance sheet and per-document async gate for active SignalR sessions.
// Registered as Singleton because SignalR groups are write-only (cannot be enumerated) and
// HTTP sharing requests need to coordinate live revocations with concurrent JoinDocument calls.
public sealed class DocumentConnectionTracker
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, Dictionary<string, TrackedDocumentConnection>> _connectionsByDocument = [];
    private readonly Dictionary<string, HashSet<Guid>> _documentsByConnection = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, DocumentGateEntry> _documentGates = [];

    // Serializes JoinDocument registration against live revocation/role-sync for the same document.
    // Reference-counted so idle semaphores are removed and disposed once no callers remain.
    public async Task<IAsyncDisposable> AcquireDocumentGateAsync(Guid documentId, CancellationToken ct = default)
    {
        DocumentGateEntry entry;
        lock (_gate)
        {
            if (!_documentGates.TryGetValue(documentId, out entry!))
            {
                entry = new DocumentGateEntry();
                _documentGates[documentId] = entry;
            }

            entry.Waiters++;
        }

        try
        {
            await entry.Semaphore.WaitAsync(ct);
        }
        catch
        {
            ReleaseGateReference(documentId, entry);
            throw;
        }

        return new DocumentGateLease(this, documentId, entry);
    }

    public void Track(Guid documentId, string connectionId, Guid? userId, EffectiveRole role)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);

        lock (_gate)
        {
            if (!_connectionsByDocument.TryGetValue(documentId, out var documentConnections))
            {
                documentConnections = new Dictionary<string, TrackedDocumentConnection>(StringComparer.Ordinal);
                _connectionsByDocument[documentId] = documentConnections;
            }

            documentConnections[connectionId] = new TrackedDocumentConnection(connectionId, userId, role);

            if (!_documentsByConnection.TryGetValue(connectionId, out var trackedDocuments))
            {
                trackedDocuments = [];
                _documentsByConnection[connectionId] = trackedDocuments;
            }

            trackedDocuments.Add(documentId);
        }
    }

    public void Untrack(Guid documentId, string connectionId)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return;
        }

        lock (_gate)
        {
            if (_connectionsByDocument.TryGetValue(documentId, out var documentConnections))
            {
                documentConnections.Remove(connectionId);
                if (documentConnections.Count == 0)
                {
                    _connectionsByDocument.Remove(documentId);
                }
            }

            if (_documentsByConnection.TryGetValue(connectionId, out var trackedDocuments))
            {
                trackedDocuments.Remove(documentId);
                if (trackedDocuments.Count == 0)
                {
                    _documentsByConnection.Remove(connectionId);
                }
            }
        }
    }

    // Cleans up every document membership for a dropped SignalR connection so memory never leaks.
    public IReadOnlyList<Guid> UntrackConnection(string connectionId)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return [];
        }

        lock (_gate)
        {
            if (!_documentsByConnection.Remove(connectionId, out var trackedDocuments))
            {
                return [];
            }

            var removedFrom = trackedDocuments.ToArray();
            foreach (var documentId in removedFrom)
            {
                if (_connectionsByDocument.TryGetValue(documentId, out var documentConnections))
                {
                    documentConnections.Remove(connectionId);
                    if (documentConnections.Count == 0)
                    {
                        _connectionsByDocument.Remove(documentId);
                    }
                }
            }

            return removedFrom;
        }
    }

    public void UpdateRole(Guid documentId, string connectionId, EffectiveRole newRole)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return;
        }

        lock (_gate)
        {
            if (_connectionsByDocument.TryGetValue(documentId, out var documentConnections) &&
                documentConnections.TryGetValue(connectionId, out var existing))
            {
                documentConnections[connectionId] = existing with { Role = newRole };
            }
        }
    }

    public bool TryGetRole(Guid documentId, string connectionId, out EffectiveRole role)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            role = EffectiveRole.None;
            return false;
        }

        lock (_gate)
        {
            if (_connectionsByDocument.TryGetValue(documentId, out var documentConnections) &&
                documentConnections.TryGetValue(connectionId, out var existing))
            {
                role = existing.Role;
                return true;
            }
        }

        role = EffectiveRole.None;
        return false;
    }

    public IReadOnlyList<TrackedDocumentConnection> GetConnections(Guid documentId)
    {
        lock (_gate)
        {
            return _connectionsByDocument.TryGetValue(documentId, out var documentConnections)
                ? [.. documentConnections.Values]
                : [];
        }
    }

    public IReadOnlyList<TrackedDocumentConnection> GetUserConnections(Guid documentId, Guid userId)
    {
        lock (_gate)
        {
            if (!_connectionsByDocument.TryGetValue(documentId, out var documentConnections))
            {
                return [];
            }

            List<TrackedDocumentConnection> matches = [];
            foreach (var connection in documentConnections.Values)
            {
                if (connection.UserId == userId)
                {
                    matches.Add(connection);
                }
            }

            return matches;
        }
    }

    private void ReleaseGate(Guid documentId, DocumentGateEntry entry)
    {
        entry.Semaphore.Release();
        ReleaseGateReference(documentId, entry);
    }

    private void ReleaseGateReference(Guid documentId, DocumentGateEntry entry)
    {
        var shouldDispose = false;
        lock (_gate)
        {
            entry.Waiters--;
            if (entry.Waiters == 0 &&
                _documentGates.TryGetValue(documentId, out var current) &&
                ReferenceEquals(current, entry))
            {
                _documentGates.Remove(documentId);
                shouldDispose = true;
            }
        }

        if (shouldDispose)
        {
            entry.Semaphore.Dispose();
        }
    }

    private sealed class DocumentGateEntry
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int Waiters;
    }

    private sealed class DocumentGateLease(
        DocumentConnectionTracker owner,
        Guid documentId,
        DocumentGateEntry entry) : IAsyncDisposable
    {
        private int _released;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                owner.ReleaseGate(documentId, entry);
            }

            return ValueTask.CompletedTask;
        }
    }
}
