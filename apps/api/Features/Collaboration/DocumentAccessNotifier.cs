using Api.Common;
using Api.Data.Entities;
using Microsoft.AspNetCore.SignalR;

namespace Api.Features.Collaboration;

// Decouples HTTP sharing mutations from SignalR transport plumbing while enforcing
// immediate live access downgrades and group eviction for active collaborators.
public interface IDocumentAccessNotifier
{
    Task SyncUserAccessAsync(Guid documentId, Guid userId, CancellationToken ct = default);
    Task SyncDocumentAccessAsync(Guid documentId, CancellationToken ct = default);
}

public sealed class DocumentAccessNotifier(
    IDocumentAccessService accessService,
    DocumentConnectionTracker connectionTracker,
    IHubContext<DocumentHub> hubContext,
    ILogger<DocumentAccessNotifier> logger) : IDocumentAccessNotifier
{
    // Post-commit revocation runs with a server-owned timeout instead of the HTTP request's
    // CancellationToken so an owner disconnecting after commit cannot abort evicting revoked tabs.
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ClientSendTimeout = TimeSpan.FromSeconds(3);

    public async Task SyncUserAccessAsync(Guid documentId, Guid userId, CancellationToken ct = default)
    {
        using var opCts = new CancellationTokenSource(OperationTimeout);
        var opCt = opCts.Token;

        // Serialize per document so concurrent sharing edits and JoinDocument calls cannot
        // interleave out of order or leave a connection tracked with a stale role.
        await using (await connectionTracker.AcquireDocumentGateAsync(documentId, opCt))
        {
            var connections = connectionTracker.GetUserConnections(documentId, userId);
            if (connections.Count == 0)
            {
                return;
            }

            // Recompute effective role through DocumentAccessService rather than assuming "None":
            // removing an explicit Editor invite on a Public-Viewer doc downgrades to Viewer, not None.
            var newRole = await accessService.GetEffectiveRoleAsync(userId, documentId, opCt);
            await ApplyUpdatesAsync(documentId, [(connections, newRole)], opCt);
        }
    }

    public async Task SyncDocumentAccessAsync(Guid documentId, CancellationToken ct = default)
    {
        using var opCts = new CancellationTokenSource(OperationTimeout);
        var opCt = opCts.Token;

        await using (await connectionTracker.AcquireDocumentGateAsync(documentId, opCt))
        {
            var connections = connectionTracker.GetConnections(documentId);
            if (connections.Count == 0)
            {
                return;
            }

            // Group by UserId (including null for anonymous guests) so multi-tab users trigger
            // one permission lookup instead of one per tab.
            List<(IReadOnlyList<TrackedDocumentConnection> Connections, EffectiveRole NewRole)> resolved = [];
            foreach (var group in connections.GroupBy(c => c.UserId))
            {
                var newRole = await accessService.GetEffectiveRoleAsync(group.Key, documentId, opCt);
                resolved.Add(([.. group], newRole));
            }

            await ApplyUpdatesAsync(documentId, resolved, opCt);
        }
    }

    private async Task ApplyUpdatesAsync(
        Guid documentId,
        IReadOnlyList<(IReadOnlyList<TrackedDocumentConnection> Connections, EffectiveRole NewRole)> resolvedGroups,
        CancellationToken opCt)
    {
        var groupName = DocumentHub.GroupName(documentId);
        List<TrackedDocumentConnection> evicted = [];
        List<(TrackedDocumentConnection Connection, EffectiveRole NewRole)> roleChanges = [];

        // Phase 1: Evict EVERY revoked connection from the SignalR group BEFORE sending any
        // AccessChanged notifications so a slow or failing client can never delay evicting others.
        foreach (var (connections, newRole) in resolvedGroups)
        {
            foreach (var connection in connections)
            {
                // Skip unaffected connections (e.g., an explicitly invited Editor stays Editor
                // when a Public link is switched back to Private).
                if (connection.Role == newRole)
                {
                    continue;
                }

                if (newRole == EffectiveRole.None)
                {
                    try
                    {
                        // Remove from SignalR group BEFORE untracking so a failed removal never
                        // causes the tracker to forget a connection that is still receiving broadcasts.
                        await hubContext.Groups.RemoveFromGroupAsync(connection.ConnectionId, groupName, opCt);
                        connectionTracker.Untrack(documentId, connection.ConnectionId);
                        evicted.Add(connection);

                        logger.LogInformation(
                            "Evicted revoked connection from document. DocumentId={DocumentId} UserId={UserId} ConnectionId={ConnectionId}",
                            documentId,
                            connection.UserId,
                            connection.ConnectionId);
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(
                            ex,
                            "Failed to evict revoked connection from SignalR group. DocumentId={DocumentId} UserId={UserId} ConnectionId={ConnectionId}",
                            documentId,
                            connection.UserId,
                            connection.ConnectionId);
                    }
                }
                else
                {
                    connectionTracker.UpdateRole(documentId, connection.ConnectionId, newRole);
                    roleChanges.Add((connection, newRole));
                }
            }
        }

        // Phase 2: Push AccessChanged notifications with per-connection fault isolation so a
        // stalled or disconnected socket never aborts notifying remaining tabs or fails HTTP callers.
        foreach (var connection in evicted)
        {
            await SendAccessChangedSafeAsync(documentId, connection, EffectiveRole.None, opCt);
        }

        foreach (var (connection, newRole) in roleChanges)
        {
            await SendAccessChangedSafeAsync(documentId, connection, newRole, opCt);
        }
    }

    private async Task SendAccessChangedSafeAsync(
        Guid documentId,
        TrackedDocumentConnection connection,
        EffectiveRole newRole,
        CancellationToken opCt)
    {
        try
        {
            using var sendCts = CancellationTokenSource.CreateLinkedTokenSource(opCt);
            sendCts.CancelAfter(ClientSendTimeout);

            await hubContext.Clients.Client(connection.ConnectionId)
                .SendAsync(DocumentHub.AccessChangedEvent, newRole.ToString(), sendCts.Token);

            logger.LogInformation(
                "Sent AccessChanged to live connection. DocumentId={DocumentId} UserId={UserId} OldRole={OldRole} NewRole={NewRole} ConnectionId={ConnectionId}",
                documentId,
                connection.UserId,
                connection.Role,
                newRole,
                connection.ConnectionId);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to send AccessChanged notification. DocumentId={DocumentId} UserId={UserId} NewRole={NewRole} ConnectionId={ConnectionId}",
                documentId,
                connection.UserId,
                newRole,
                connection.ConnectionId);
        }
    }
}
