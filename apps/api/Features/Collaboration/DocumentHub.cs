using System.Security.Claims;
using Api.Common;
using Api.Data.Entities;
using Microsoft.AspNetCore.SignalR;

namespace Api.Features.Collaboration;

// Real-time collaboration hub mounted at /hubs/documents (docs/api-contract.md Section 4).
// Intentionally omits class-level [Authorize] so anonymous visitors can join public documents;
// every hub method enforces fail-closed permissions via IDocumentAccessService.
public sealed class DocumentHub(
    IDocumentAccessService accessService,
    ICollaborationRepository collaborationRepository,
    DocumentConnectionTracker connectionTracker,
    ILogger<DocumentHub> logger) : Hub
{
    public const int MaxUpdateBytes = CollaborationRepository.MaxUpdateBytes;
    public const int MaxAwarenessBytes = 16 * 1024;
    public const int MaxSnapshotBytes = CollaborationRepository.MaxSnapshotBytes;

    public const string ReceiveUpdateEvent = "ReceiveUpdate";
    public const string ReceiveAwarenessEvent = "ReceiveAwareness";
    public const string AccessChangedEvent = "AccessChanged";

    // Bounded server-owned timeout for post-commit broadcasts and cleanup so a disconnecting
    // caller cannot cancel delivery of an already-committed edit or skip group cleanup.
    private static readonly TimeSpan PostCommitTimeout = TimeSpan.FromSeconds(10);

    public static string GroupName(Guid documentId) => $"doc:{documentId}";

    public async Task<InitialSyncDto> JoinDocument(Guid docId)
    {
        var ct = Context.ConnectionAborted;
        var userId = GetCallerUserId();
        var initialRole = await accessService.GetEffectiveRoleAsync(userId, docId, ct);

        // Fast-fail unauthorized callers before acquiring the per-document gate or touching groups.
        if (initialRole == EffectiveRole.None)
        {
            logger.LogWarning(
                "Rejected JoinDocument for unauthorized caller. DocumentId={DocumentId} UserId={UserId} ConnectionId={ConnectionId}",
                docId,
                userId,
                Context.ConnectionId);
            throw new HubException("Forbidden");
        }

        var groupName = GroupName(docId);

        // Serialize authorization re-check, SignalR group subscription, and tracker registration
        // against concurrent live revocations. Joining the group BEFORE LoadAsync closes the gap
        // where updates committed during hydration would otherwise be missed (the client buffers
        // pre-init ReceiveUpdate frames and deduplicates via Yjs CRDT).
        await using (await connectionTracker.AcquireDocumentGateAsync(docId, ct))
        {
            var verifiedRole = await accessService.GetEffectiveRoleAsync(userId, docId, ct);
            if (verifiedRole == EffectiveRole.None)
            {
                logger.LogWarning(
                    "Rejected JoinDocument after concurrent revocation. DocumentId={DocumentId} UserId={UserId} ConnectionId={ConnectionId}",
                    docId,
                    userId,
                    Context.ConnectionId);
                throw new HubException("Forbidden");
            }

            await Groups.AddToGroupAsync(Context.ConnectionId, groupName, ct);
            connectionTracker.Track(docId, Context.ConnectionId, userId, verifiedRole);
        }

        try
        {
            var state = await collaborationRepository.LoadAsync(docId, ct);
            if (state is null)
            {
                await CleanupJoinedConnectionAsync(docId, groupName);
                throw new HubException("Forbidden");
            }

            // Anonymous public visitors receive "Guest", which the client presence layer formats
            // into a deterministic per-tab label (e.g., "Guest A1B2").
            string displayName;
            if (userId.HasValue)
            {
                var storedName = await collaborationRepository.GetUserDisplayNameAsync(userId.Value, ct);
                displayName = string.IsNullOrWhiteSpace(storedName) ? "User" : storedName;
            }
            else
            {
                displayName = "Guest";
            }

            // If live revocation evicted or downgraded this connection while LoadAsync was running,
            // reflect the latest authoritative state instead of returning a stale role.
            if (!connectionTracker.TryGetRole(docId, Context.ConnectionId, out var currentRole))
            {
                throw new HubException("Forbidden");
            }

            logger.LogInformation(
                "Connection joined document. DocumentId={DocumentId} UserId={UserId} Role={Role} ConnectionId={ConnectionId}",
                docId,
                userId,
                currentRole,
                Context.ConnectionId);

            return new InitialSyncDto(
                state.Snapshot,
                state.Updates,
                state.LatestSeq,
                currentRole.ToString(),
                displayName);
        }
        catch (HubException)
        {
            throw;
        }
        catch
        {
            await CleanupJoinedConnectionAsync(docId, groupName);
            throw;
        }
    }

    public async Task LeaveDocument(Guid docId)
    {
        using var leaveCts = new CancellationTokenSource(PostCommitTimeout);
        try
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(docId), leaveCts.Token);
        }
        finally
        {
            connectionTracker.Untrack(docId, Context.ConnectionId);
        }
    }

    public async Task SendUpdate(Guid docId, byte[] update)
    {
        // Enforce payload size cap before touching the database to shed oversized traffic cheaply.
        if (update is null || update.Length == 0 || update.Length > MaxUpdateBytes)
        {
            throw new HubException("Update payload must be between 1 byte and 256 KB.");
        }

        var ct = Context.ConnectionAborted;
        var userId = GetCallerUserId();

        // Re-verify write permissions on every update so a Viewer or recently revoked user
        // cannot bypass client-side read-only UI locks via browser DevTools.
        var role = await accessService.GetEffectiveRoleAsync(userId, docId, ct);
        if (role is not (EffectiveRole.Owner or EffectiveRole.Editor))
        {
            logger.LogWarning(
                "Rejected SendUpdate without write permission. DocumentId={DocumentId} UserId={UserId} Role={Role} ConnectionId={ConnectionId}",
                docId,
                userId,
                role,
                Context.ConnectionId);
            throw new HubException("Forbidden");
        }

        long seq;
        try
        {
            seq = await collaborationRepository.AppendAsync(docId, userId, update, ct);
        }
        catch (NotFoundException)
        {
            throw new HubException("Forbidden");
        }

        // Switch to a bounded server-owned token after persistence commits so a sender closing
        // their tab cannot cancel delivery of the committed update to other collaborators.
        using var broadcastCts = new CancellationTokenSource(PostCommitTimeout);
        await Clients.OthersInGroup(GroupName(docId))
            .SendAsync(ReceiveUpdateEvent, update, seq, broadcastCts.Token);
    }

    public async Task SendAwareness(Guid docId, byte[] state)
    {
        if (state is null || state.Length == 0 || state.Length > MaxAwarenessBytes)
        {
            throw new HubException("Awareness payload must be between 1 byte and 16 KB.");
        }

        var ct = Context.ConnectionAborted;
        var userId = GetCallerUserId();
        var role = await accessService.GetEffectiveRoleAsync(userId, docId, ct);

        if (role == EffectiveRole.None)
        {
            throw new HubException("Forbidden");
        }

        // Awareness (live cursors and online presence) is ephemeral and never persisted to PostgreSQL.
        await Clients.OthersInGroup(GroupName(docId)).SendAsync(ReceiveAwarenessEvent, state, ct);
    }

    public async Task SaveSnapshot(Guid docId, byte[] snapshot, long upToSeq)
    {
        if (snapshot is null || snapshot.Length == 0 || snapshot.Length > MaxSnapshotBytes)
        {
            throw new HubException("Snapshot payload must be between 1 byte and 1 MB.");
        }

        if (upToSeq < 0)
        {
            throw new HubException("Snapshot sequence cannot be negative.");
        }

        var ct = Context.ConnectionAborted;
        var userId = GetCallerUserId();
        var role = await accessService.GetEffectiveRoleAsync(userId, docId, ct);

        if (role is not (EffectiveRole.Owner or EffectiveRole.Editor))
        {
            logger.LogWarning(
                "Rejected SaveSnapshot without write permission. DocumentId={DocumentId} UserId={UserId} Role={Role} ConnectionId={ConnectionId}",
                docId,
                userId,
                role,
                Context.ConnectionId);
            throw new HubException("Forbidden");
        }

        try
        {
            await collaborationRepository.SaveSnapshotAsync(docId, snapshot, upToSeq, ct);
        }
        catch (NotFoundException)
        {
            throw new HubException("Forbidden");
        }
        catch (ArgumentOutOfRangeException)
        {
            // Return a fixed message rather than leaking internal C# parameter names.
            throw new HubException("Snapshot sequence is out of range.");
        }
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        // SignalR removes disconnected clients from groups automatically; untrack them here
        // so live revocation lookups never iterate over stale connection IDs.
        connectionTracker.UntrackConnection(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    private async Task CleanupJoinedConnectionAsync(Guid docId, string groupName)
    {
        using var cleanupCts = new CancellationTokenSource(PostCommitTimeout);
        try
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName, cleanupCts.Token);
        }
        finally
        {
            connectionTracker.Untrack(docId, Context.ConnectionId);
        }
    }

    private Guid? GetCallerUserId()
    {
        if (Context.User?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var rawId = Context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(rawId, out var userId) ? userId : null;
    }
}
