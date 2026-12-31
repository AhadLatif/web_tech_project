using System.Net;
using System.Net.WebSockets;
using System.Security.Claims;
using Api.Common;
using Api.Data;
using Api.Data.Entities;
using Api.Features.Collaboration;
using Api.Features.Sharing;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Api.Tests.Collaboration;

// Integration tests covering DocumentHub authorization, payload caps, atomic snapshot compaction,
// ephemeral awareness, live revocation via SharingService -> DocumentAccessNotifier, DI lifetimes,
// and /hubs/documents transport/origin protections.
[Collection(nameof(CollaborationDatabaseFixture))]
public sealed class DocumentHubSecurityTests(
    CollaborationDatabaseFixture fixture)
    : IAsyncLifetime
{
    private readonly List<IServiceScope> _scopes = [];
    private readonly Guid _ownerId = Guid.CreateVersion7();
    private readonly Guid _editorId = Guid.CreateVersion7();
    private readonly Guid _viewerId = Guid.CreateVersion7();
    private readonly Guid _outsiderId = Guid.CreateVersion7();

    public async Task InitializeAsync()
    {
        var db = CreateDb();
        db.Users.AddRange(
            CreateUser(_ownerId, "Ali Owner", "owner"),
            CreateUser(_editorId, "Sara Editor", "editor"),
            CreateUser(_viewerId, "Bilal Viewer", "viewer"),
            CreateUser(_outsiderId, "Zain Outsider", "outsider"));

        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        try
        {
            var db = CreateDb();
            var userIds = new[] { _ownerId, _editorId, _viewerId, _outsiderId };
            await db.Users.Where(u => userIds.Contains(u.Id)).ExecuteDeleteAsync();
        }
        finally
        {
            foreach (var scope in _scopes)
            {
                scope.Dispose();
            }
        }
    }

    [Fact]
    public async Task JoinDocument_UnauthorizedAnonymousOrOutsiderOnPrivateDoc_ThrowsForbidden()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        var tracker = new DocumentConnectionTracker();

        var (anonHub, _, anonGroups) = CreateHub(tracker, "conn-anon", userId: null);
        var anonEx = await Assert.ThrowsAsync<HubException>(() => anonHub.JoinDocument(doc.Id));
        Assert.Equal("Forbidden", anonEx.Message);
        Assert.Empty(anonGroups.Added);

        var (outsiderHub, _, outsiderGroups) = CreateHub(tracker, "conn-outsider", _outsiderId);
        var outsiderEx = await Assert.ThrowsAsync<HubException>(() => outsiderHub.JoinDocument(doc.Id));
        Assert.Equal("Forbidden", outsiderEx.Message);
        Assert.Empty(outsiderGroups.Added);

        Assert.Empty(tracker.GetConnections(doc.Id));
    }

    [Fact]
    public async Task JoinDocument_SubscribesToGroupBeforeLoadingStateAndCleansUpOnLoadFailure()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        var tracker = new DocumentConnectionTracker();
        var events = new List<string>();
        var groups = new RecordingGroupManager(events);
        var repo = new RecordingLoadRepository(events, shouldThrow: true);

        var hub = new DocumentHub(
            new DocumentAccessService(CreateDb()),
            repo,
            tracker,
            NullLogger<DocumentHub>.Instance)
        {
            Context = new FakeHubCallerContext("conn-owner", _ownerId),
            Clients = new RecordingHubCallerClients(),
            Groups = groups
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => hub.JoinDocument(doc.Id));

        // AddToGroup must happen BEFORE LoadAsync so no live updates are dropped during hydration,
        // and cleanup must remove from group + untrack when LoadAsync fails.
        Assert.Equal(
            [
                $"AddToGroup:conn-owner:{DocumentHub.GroupName(doc.Id)}",
                "LoadAsync",
                $"RemoveFromGroup:conn-owner:{DocumentHub.GroupName(doc.Id)}"
            ],
            events);
        Assert.Empty(tracker.GetConnections(doc.Id));
    }

    [Fact]
    public async Task JoinDocument_OwnerAndAnonymousPublicViewer_ReturnsInitialSyncAndTracksConnections()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Public, DocumentRole.Viewer);
        var repo = new CollaborationRepository(CreateDb());
        var seq = await repo.AppendAsync(doc.Id, _ownerId, [5, 6]);
        var tracker = new DocumentConnectionTracker();

        var (ownerHub, _, ownerGroups) = CreateHub(tracker, "conn-owner", _ownerId);
        var ownerSync = await ownerHub.JoinDocument(doc.Id);
        Assert.Equal("Owner", ownerSync.EffectiveRole);
        Assert.Equal("Ali Owner", ownerSync.DisplayName);
        Assert.Equal(seq, ownerSync.LatestSeq);
        Assert.Equal(new byte[] { 5, 6 }, Assert.Single(ownerSync.Updates));
        Assert.Contains(("conn-owner", DocumentHub.GroupName(doc.Id)), ownerGroups.Added);

        var (guestHub, _, guestGroups) = CreateHub(tracker, "conn-guest", userId: null);
        var guestSync = await guestHub.JoinDocument(doc.Id);
        Assert.Equal("Viewer", guestSync.EffectiveRole);
        Assert.Equal("Guest", guestSync.DisplayName);
        Assert.Contains(("conn-guest", DocumentHub.GroupName(doc.Id)), guestGroups.Added);

        var tracked = tracker.GetConnections(doc.Id);
        Assert.Equal(2, tracked.Count);
        Assert.Contains(tracked, c => c.ConnectionId == "conn-guest" && c.UserId is null && c.Role == EffectiveRole.Viewer);
    }

    [Fact]
    public async Task SendUpdate_AsViewer_ThrowsHubExceptionAndWritesZeroRows()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        await GrantAsync(doc.Id, _viewerId, DocumentRole.Viewer);
        var tracker = new DocumentConnectionTracker();

        var (viewerHub, clients, _) = CreateHub(tracker, "conn-viewer", _viewerId);
        await viewerHub.JoinDocument(doc.Id);

        var ex = await Assert.ThrowsAsync<HubException>(() => viewerHub.SendUpdate(doc.Id, [1, 2, 3]));
        Assert.Equal("Forbidden", ex.Message);

        Assert.False(await CreateDb().DocumentUpdates.AnyAsync(u => u.DocumentId == doc.Id));
        Assert.Empty(clients.SentMessages);
    }

    [Fact]
    public async Task SendUpdate_AsAnonymousOnPublicViewer_ThrowsHubExceptionAndWritesZeroRows()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Public, DocumentRole.Viewer);
        var tracker = new DocumentConnectionTracker();

        var (guestHub, clients, _) = CreateHub(tracker, "conn-guest", userId: null);
        await guestHub.JoinDocument(doc.Id);

        var ex = await Assert.ThrowsAsync<HubException>(() => guestHub.SendUpdate(doc.Id, [1, 2]));
        Assert.Equal("Forbidden", ex.Message);

        Assert.False(await CreateDb().DocumentUpdates.AnyAsync(u => u.DocumentId == doc.Id));
        Assert.Empty(clients.SentMessages);
    }

    [Fact]
    public async Task SendUpdate_AsEditorAndAnonymousPublicEditor_PersistsAndBroadcastsToOthersInGroup()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Public, DocumentRole.Editor);
        await GrantAsync(doc.Id, _editorId, DocumentRole.Editor);
        var tracker = new DocumentConnectionTracker();

        var (editorHub, editorClients, _) = CreateHub(tracker, "conn-editor", _editorId);
        await editorHub.SendUpdate(doc.Id, [10, 20]);

        var (guestHub, guestClients, _) = CreateHub(tracker, "conn-guest", userId: null);
        await guestHub.SendUpdate(doc.Id, [30, 40]);

        var rows = await CreateDb().DocumentUpdates
            .AsNoTracking()
            .Where(u => u.DocumentId == doc.Id)
            .OrderBy(u => u.Id)
            .ToListAsync();

        Assert.Equal(2, rows.Count);
        Assert.Equal(_editorId, rows[0].ActorUserId);
        Assert.Null(rows[1].ActorUserId);

        var editorBroadcast = Assert.Single(editorClients.SentMessages);
        Assert.Equal($"OthersInGroup:{DocumentHub.GroupName(doc.Id)}", editorBroadcast.Target);
        Assert.Equal(DocumentHub.ReceiveUpdateEvent, editorBroadcast.Method);
        Assert.Equal(new byte[] { 10, 20 }, editorBroadcast.Args[0]);
        Assert.Equal(rows[0].Id, editorBroadcast.Args[1]);

        var guestBroadcast = Assert.Single(guestClients.SentMessages);
        Assert.Equal(rows[1].Id, guestBroadcast.Args[1]);
    }

    [Fact]
    public async Task SendUpdate_AcceptsExactMaxPayloadSize_AndRejectsNullEmptyOrOversized()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        var tracker = new DocumentConnectionTracker();
        var (ownerHub, clients, _) = CreateHub(tracker, "conn-owner", _ownerId);

        await Assert.ThrowsAsync<HubException>(() => ownerHub.SendUpdate(doc.Id, null!));
        await Assert.ThrowsAsync<HubException>(() => ownerHub.SendUpdate(doc.Id, []));
        await Assert.ThrowsAsync<HubException>(() => ownerHub.SendUpdate(doc.Id, new byte[DocumentHub.MaxUpdateBytes + 1]));
        Assert.False(await CreateDb().DocumentUpdates.AnyAsync(u => u.DocumentId == doc.Id));
        Assert.Empty(clients.SentMessages);

        // Exact 256 KB boundary must succeed.
        await ownerHub.SendUpdate(doc.Id, new byte[DocumentHub.MaxUpdateBytes]);
        Assert.Single(clients.SentMessages);
    }

    [Fact]
    public async Task SendAwareness_ValidPayloadAndMaxBoundary_BroadcastsOnlyAndNeverPersistsToPostgres()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        await GrantAsync(doc.Id, _viewerId, DocumentRole.Viewer);
        var tracker = new DocumentConnectionTracker();

        var (viewerHub, clients, _) = CreateHub(tracker, "conn-viewer", _viewerId);
        var payload = new byte[DocumentHub.MaxAwarenessBytes];
        payload[0] = 7;
        await viewerHub.SendAwareness(doc.Id, payload);

        var broadcast = Assert.Single(clients.SentMessages);
        Assert.Equal($"OthersInGroup:{DocumentHub.GroupName(doc.Id)}", broadcast.Target);
        Assert.Equal(DocumentHub.ReceiveAwarenessEvent, broadcast.Method);
        Assert.Equal(payload, broadcast.Args[0]);

        Assert.False(await CreateDb().DocumentUpdates.AnyAsync(u => u.DocumentId == doc.Id));
    }

    [Fact]
    public async Task SendAwareness_UnauthorizedOrInvalidPayload_ThrowsHubExceptionWithoutBroadcasting()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        var tracker = new DocumentConnectionTracker();

        var (anonHub, anonClients, _) = CreateHub(tracker, "conn-anon", userId: null);
        var anonEx = await Assert.ThrowsAsync<HubException>(() => anonHub.SendAwareness(doc.Id, [1, 2]));
        Assert.Equal("Forbidden", anonEx.Message);
        Assert.Empty(anonClients.SentMessages);

        var (outsiderHub, outsiderClients, _) = CreateHub(tracker, "conn-outsider", _outsiderId);
        var outsiderEx = await Assert.ThrowsAsync<HubException>(() => outsiderHub.SendAwareness(doc.Id, [1, 2]));
        Assert.Equal("Forbidden", outsiderEx.Message);
        Assert.Empty(outsiderClients.SentMessages);

        var (ownerHub, ownerClients, _) = CreateHub(tracker, "conn-owner", _ownerId);
        await Assert.ThrowsAsync<HubException>(() => ownerHub.SendAwareness(doc.Id, null!));
        await Assert.ThrowsAsync<HubException>(() => ownerHub.SendAwareness(doc.Id, []));
        await Assert.ThrowsAsync<HubException>(() => ownerHub.SendAwareness(doc.Id, new byte[DocumentHub.MaxAwarenessBytes + 1]));
        Assert.Empty(ownerClients.SentMessages);
    }

    [Fact]
    public async Task SaveSnapshot_EnforcesPermissionsBoundsAndCleanErrors_AndCompactsForEditor()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        await GrantAsync(doc.Id, _editorId, DocumentRole.Editor);
        await GrantAsync(doc.Id, _viewerId, DocumentRole.Viewer);
        var tracker = new DocumentConnectionTracker();

        var (editorHub, _, _) = CreateHub(tracker, "conn-editor", _editorId);
        await editorHub.SendUpdate(doc.Id, [1]);
        await editorHub.SendUpdate(doc.Id, [2]);

        var seqs = await CreateDb().DocumentUpdates
            .AsNoTracking()
            .Where(u => u.DocumentId == doc.Id)
            .OrderBy(u => u.Id)
            .Select(u => u.Id)
            .ToListAsync();

        // Viewer, outsider, and anonymous callers are rejected.
        var (viewerHub, _, _) = CreateHub(tracker, "conn-viewer", _viewerId);
        Assert.Equal("Forbidden", (await Assert.ThrowsAsync<HubException>(() => viewerHub.SaveSnapshot(doc.Id, [9], seqs[1]))).Message);

        var (outsiderHub, _, _) = CreateHub(tracker, "conn-outsider", _outsiderId);
        Assert.Equal("Forbidden", (await Assert.ThrowsAsync<HubException>(() => outsiderHub.SaveSnapshot(doc.Id, [9], seqs[1]))).Message);

        var (anonHub, _, _) = CreateHub(tracker, "conn-anon", userId: null);
        Assert.Equal("Forbidden", (await Assert.ThrowsAsync<HubException>(() => anonHub.SaveSnapshot(doc.Id, [9], seqs[1]))).Message);

        // Invalid payloads & out-of-range sequence return clean fixed errors without leaking C# parameter names.
        await Assert.ThrowsAsync<HubException>(() => editorHub.SaveSnapshot(doc.Id, null!, seqs[0]));
        await Assert.ThrowsAsync<HubException>(() => editorHub.SaveSnapshot(doc.Id, [], seqs[0]));
        await Assert.ThrowsAsync<HubException>(() => editorHub.SaveSnapshot(doc.Id, new byte[DocumentHub.MaxSnapshotBytes + 1], seqs[0]));
        await Assert.ThrowsAsync<HubException>(() => editorHub.SaveSnapshot(doc.Id, [9], -1));

        var futureSeqEx = await Assert.ThrowsAsync<HubException>(() => editorHub.SaveSnapshot(doc.Id, [9], seqs[1] + 99));
        Assert.DoesNotContain("Parameter", futureSeqEx.Message, StringComparison.OrdinalIgnoreCase);

        // Valid compaction at exact max 1 MB boundary succeeds atomically.
        var maxSnapshot = new byte[DocumentHub.MaxSnapshotBytes];
        maxSnapshot[0] = 42;
        await editorHub.SaveSnapshot(doc.Id, maxSnapshot, seqs[0]);

        var verifyDb = CreateDb();
        var updatedDoc = await verifyDb.Documents.AsNoTracking().SingleAsync(d => d.Id == doc.Id);
        Assert.Equal(maxSnapshot, updatedDoc.YjsSnapshot);
        Assert.Equal(seqs[0], updatedDoc.SnapshotSeq);

        var remaining = await verifyDb.DocumentUpdates
            .AsNoTracking()
            .Where(u => u.DocumentId == doc.Id)
            .Select(u => u.Id)
            .ToListAsync();
        Assert.Equal([seqs[1]], remaining);
    }

    [Fact]
    public async Task LeaveDocument_And_OnDisconnectedAsync_CleanUpGroupAndTracker()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        var tracker = new DocumentConnectionTracker();

        var (hub1, _, groups1) = CreateHub(tracker, "conn-1", _ownerId);
        await hub1.JoinDocument(doc.Id);
        await hub1.LeaveDocument(doc.Id);
        Assert.Contains(("conn-1", DocumentHub.GroupName(doc.Id)), groups1.Removed);
        Assert.Empty(tracker.GetConnections(doc.Id));

        var (hub2, _, _) = CreateHub(tracker, "conn-2", _ownerId);
        await hub2.JoinDocument(doc.Id);
        Assert.Single(tracker.GetConnections(doc.Id));

        await hub2.OnDisconnectedAsync(exception: null);
        Assert.Empty(tracker.GetConnections(doc.Id));
    }

    [Fact]
    public async Task LiveRevocation_MultiTabRemovePermissionOnPrivateDoc_EvictsAllTabsBeforeNotifyingAndBlocksFutureEdits()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        await GrantAsync(doc.Id, _editorId, DocumentRole.Editor);

        var tracker = new DocumentConnectionTracker();
        var (tab1, _, _) = CreateHub(tracker, "conn-editor-1", _editorId);
        var (tab2, _, _) = CreateHub(tracker, "conn-editor-2", _editorId);
        await tab1.JoinDocument(doc.Id);
        await tab2.JoinDocument(doc.Id);

        var (sharingService, hubContext) = CreateSharingStack(tracker);

        await sharingService.RemovePermissionAsync(_ownerId, doc.Id, _editorId);

        // Phase 1 must remove BOTH tabs from the SignalR group BEFORE Phase 2 sends ANY AccessChanged.
        Assert.Equal(4, hubContext.Operations.Count);
        Assert.All(hubContext.Operations.Take(2), op => Assert.StartsWith("RemoveFromGroup:", op, StringComparison.Ordinal));
        Assert.All(hubContext.Operations.Skip(2), op => Assert.StartsWith("Send:Client:", op, StringComparison.Ordinal));
        Assert.Contains("Send:Client:conn-editor-1:AccessChanged:None", hubContext.Operations);
        Assert.Contains("Send:Client:conn-editor-2:AccessChanged:None", hubContext.Operations);
        Assert.Empty(tracker.GetConnections(doc.Id));

        // Subsequent SendUpdate must immediately fail server-side and write zero rows.
        var ex = await Assert.ThrowsAsync<HubException>(() => tab1.SendUpdate(doc.Id, [99]));
        Assert.Equal("Forbidden", ex.Message);
        Assert.False(await CreateDb().DocumentUpdates.AnyAsync(u => u.DocumentId == doc.Id));
    }

    [Fact]
    public async Task LiveRevocation_RemoveExplicitEditorOnPublicDocs_RecomputesFallbackRoleInsteadOfEvicting()
    {
        // Case A: Public/Viewer doc — removing explicit Editor downgrades to Viewer without evicting.
        var publicViewerDoc = await CreateDocumentAsync(DocumentVisibility.Public, DocumentRole.Viewer);
        await GrantAsync(publicViewerDoc.Id, _editorId, DocumentRole.Editor);

        var tracker = new DocumentConnectionTracker();
        var (editorHubA, _, _) = CreateHub(tracker, "conn-editor-a", _editorId);
        await editorHubA.JoinDocument(publicViewerDoc.Id);

        var (sharingServiceA, hubContextA) = CreateSharingStack(tracker);
        await sharingServiceA.RemovePermissionAsync(_ownerId, publicViewerDoc.Id, _editorId);

        Assert.Equal(["Send:Client:conn-editor-a:AccessChanged:Viewer"], hubContextA.Operations);
        Assert.Equal(EffectiveRole.Viewer, Assert.Single(tracker.GetConnections(publicViewerDoc.Id)).Role);
        await Assert.ThrowsAsync<HubException>(() => editorHubA.SendUpdate(publicViewerDoc.Id, [1]));

        // Case B: Public/Editor doc — removing explicit Editor leaves role as Editor with zero notifications.
        var publicEditorDoc = await CreateDocumentAsync(DocumentVisibility.Public, DocumentRole.Editor);
        await GrantAsync(publicEditorDoc.Id, _editorId, DocumentRole.Editor);

        var (editorHubB, _, _) = CreateHub(tracker, "conn-editor-b", _editorId);
        await editorHubB.JoinDocument(publicEditorDoc.Id);

        var (sharingServiceB, hubContextB) = CreateSharingStack(tracker);
        await sharingServiceB.RemovePermissionAsync(_ownerId, publicEditorDoc.Id, _editorId);

        Assert.Empty(hubContextB.Operations);
        Assert.Equal(EffectiveRole.Editor, Assert.Single(tracker.GetConnections(publicEditorDoc.Id)).Role);
    }

    [Fact]
    public async Task LiveRevocation_DowngradeAndUpgradeCollaborator_PushesRoleAndEnforcesWrites()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        await GrantAsync(doc.Id, _editorId, DocumentRole.Editor);

        var tracker = new DocumentConnectionTracker();
        var (editorHub, _, _) = CreateHub(tracker, "conn-editor", _editorId);
        await editorHub.JoinDocument(doc.Id);

        var editorEmail = await CreateDb().Users.Where(u => u.Id == _editorId).Select(u => u.Email!).SingleAsync();

        // Downgrade Editor -> Viewer
        var (sharingService1, hubContext1) = CreateSharingStack(tracker);
        await sharingService1.UpsertPermissionAsync(
            _ownerId,
            doc.Id,
            new UpsertPermissionRequest { Email = editorEmail, Role = "Viewer" });

        Assert.Equal(["Send:Client:conn-editor:AccessChanged:Viewer"], hubContext1.Operations);
        Assert.Equal(EffectiveRole.Viewer, Assert.Single(tracker.GetConnections(doc.Id)).Role);
        await Assert.ThrowsAsync<HubException>(() => editorHub.SendUpdate(doc.Id, [1]));

        // Upgrade Viewer -> Editor
        var (sharingService2, hubContext2) = CreateSharingStack(tracker);
        await sharingService2.UpsertPermissionAsync(
            _ownerId,
            doc.Id,
            new UpsertPermissionRequest { Email = editorEmail, Role = "Editor" });

        Assert.Equal(["Send:Client:conn-editor:AccessChanged:Editor"], hubContext2.Operations);
        Assert.Equal(EffectiveRole.Editor, Assert.Single(tracker.GetConnections(doc.Id)).Role);
        await editorHub.SendUpdate(doc.Id, [2]);
        Assert.Single(await CreateDb().DocumentUpdates.Where(u => u.DocumentId == doc.Id).ToListAsync());
    }

    [Fact]
    public async Task LiveRevocation_TightenPublicEditorToPrivate_EvictsAllGuestsAndVisitorsBeforeNotifyingAndKeepsInvitedEditor()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Public, DocumentRole.Editor);
        await GrantAsync(doc.Id, _editorId, DocumentRole.Editor);

        var tracker = new DocumentConnectionTracker();
        var (ownerHub, _, _) = CreateHub(tracker, "conn-owner", _ownerId);
        var (editorHub, _, _) = CreateHub(tracker, "conn-editor", _editorId);
        var (outsiderHub, _, _) = CreateHub(tracker, "conn-outsider", _outsiderId);
        var (guestHub, _, _) = CreateHub(tracker, "conn-guest", userId: null);

        await ownerHub.JoinDocument(doc.Id);
        await editorHub.JoinDocument(doc.Id);
        await outsiderHub.JoinDocument(doc.Id);
        await guestHub.JoinDocument(doc.Id);

        var (sharingService, hubContext) = CreateSharingStack(tracker);

        await sharingService.UpdateVisibilityAsync(
            _ownerId,
            doc.Id,
            new UpdateVisibilityRequest { Visibility = "Private", PublicRole = "None" });

        // Both revocations must evict from the group before either AccessChanged("None") send runs.
        Assert.Equal(4, hubContext.Operations.Count);
        Assert.All(hubContext.Operations.Take(2), op => Assert.StartsWith("RemoveFromGroup:", op, StringComparison.Ordinal));
        Assert.All(hubContext.Operations.Skip(2), op => Assert.StartsWith("Send:Client:", op, StringComparison.Ordinal));
        Assert.Contains($"RemoveFromGroup:conn-guest:{DocumentHub.GroupName(doc.Id)}", hubContext.Operations);
        Assert.Contains($"RemoveFromGroup:conn-outsider:{DocumentHub.GroupName(doc.Id)}", hubContext.Operations);

        // Owner and explicitly invited Editor are untouched.
        Assert.DoesNotContain(hubContext.Operations, op => op.Contains("conn-owner", StringComparison.Ordinal));
        Assert.DoesNotContain(hubContext.Operations, op => op.Contains("conn-editor", StringComparison.Ordinal));

        var remainingIds = tracker.GetConnections(doc.Id).Select(c => c.ConnectionId).OrderBy(id => id).ToArray();
        Assert.Equal(["conn-editor", "conn-owner"], remainingIds);
    }

    [Fact]
    public async Task LiveRevocation_TightenPublicEditorToPublicViewer_DowngradesGuestAndKeepsInvitedEditor()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Public, DocumentRole.Editor);
        await GrantAsync(doc.Id, _editorId, DocumentRole.Editor);
        var tracker = new DocumentConnectionTracker();

        var (editorHub, _, _) = CreateHub(tracker, "conn-editor", _editorId);
        var (guestHub, _, _) = CreateHub(tracker, "conn-guest", userId: null);
        await editorHub.JoinDocument(doc.Id);
        await guestHub.JoinDocument(doc.Id);

        var (sharingService, hubContext) = CreateSharingStack(tracker);

        await sharingService.UpdateVisibilityAsync(
            _ownerId,
            doc.Id,
            new UpdateVisibilityRequest { Visibility = "Public", PublicRole = "Viewer" });

        Assert.Equal(["Send:Client:conn-guest:AccessChanged:Viewer"], hubContext.Operations);
        Assert.Contains(tracker.GetConnections(doc.Id), c => c.ConnectionId == "conn-guest" && c.Role == EffectiveRole.Viewer);
        Assert.Contains(tracker.GetConnections(doc.Id), c => c.ConnectionId == "conn-editor" && c.Role == EffectiveRole.Editor);
    }

    [Fact]
    public async Task LiveRevocation_FailingClientSend_DoesNotAbortNotifyingRemainingTabsOrFailHttpCall()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        await GrantAsync(doc.Id, _editorId, DocumentRole.Editor);

        var tracker = new DocumentConnectionTracker();
        var (tab1, _, _) = CreateHub(tracker, "conn-bad", _editorId);
        var (tab2, _, _) = CreateHub(tracker, "conn-good", _editorId);
        await tab1.JoinDocument(doc.Id);
        await tab2.JoinDocument(doc.Id);

        var (sharingService, hubContext) = CreateSharingStack(tracker, failingClientId: "conn-bad");

        // Must complete cleanly without throwing HTTP 500 back to SharingController.
        await sharingService.RemovePermissionAsync(_ownerId, doc.Id, _editorId);

        Assert.Empty(tracker.GetConnections(doc.Id));
        Assert.Contains($"RemoveFromGroup:conn-bad:{DocumentHub.GroupName(doc.Id)}", hubContext.Operations);
        Assert.Contains($"RemoveFromGroup:conn-good:{DocumentHub.GroupName(doc.Id)}", hubContext.Operations);
        Assert.Contains("Send:Client:conn-good:AccessChanged:None", hubContext.Operations);
    }

    [Fact]
    public void DependencyInjection_RegistersDocumentConnectionTrackerAsSingleton()
    {
        using var scope1 = fixture.Factory.Services.CreateScope();
        using var scope2 = fixture.Factory.Services.CreateScope();

        var tracker1 = scope1.ServiceProvider.GetRequiredService<DocumentConnectionTracker>();
        var tracker2 = scope2.ServiceProvider.GetRequiredService<DocumentConnectionTracker>();

        Assert.Same(tracker1, tracker2);
    }

    [Fact]
    public async Task DocumentHubEndpoint_NegotiateAndWebSocketOriginValidation_WorkAsConfigured()
    {
        var client = fixture.Factory.CreateClient();
        using var response = await client.PostAsync("/hubs/documents/negotiate?negotiateVersion=1", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Disallowed WebSocket Origin must be rejected (403 Forbidden -> WebSocket handshake fails).
        var evilWsClient = fixture.Factory.Server.CreateWebSocketClient();
        evilWsClient.ConfigureRequest = req => req.Headers.Origin = "http://evil.local";
        await Assert.ThrowsAnyAsync<Exception>(() =>
            evilWsClient.ConnectAsync(new Uri("ws://localhost/hubs/documents"), CancellationToken.None));

        // Missing WebSocket Origin must also be rejected.
        var noOriginWsClient = fixture.Factory.Server.CreateWebSocketClient();
        await Assert.ThrowsAnyAsync<Exception>(() =>
            noOriginWsClient.ConnectAsync(new Uri("ws://localhost/hubs/documents"), CancellationToken.None));

        // Configured Frontend:Origin (http://localhost:5173) must be accepted.
        var allowedWsClient = fixture.Factory.Server.CreateWebSocketClient();
        allowedWsClient.ConfigureRequest = req => req.Headers.Origin = "http://localhost:5173";
        using var socket = await allowedWsClient.ConnectAsync(
            new Uri("ws://localhost/hubs/documents"),
            CancellationToken.None);
        Assert.Equal(WebSocketState.Open, socket.State);
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
    }

    private AppDbContext CreateDb()
    {
        var scope = fixture.Factory.Services.CreateScope();
        _scopes.Add(scope);
        return scope.ServiceProvider.GetRequiredService<AppDbContext>();
    }

    private (DocumentHub Hub, RecordingHubCallerClients Clients, RecordingGroupManager Groups) CreateHub(
        DocumentConnectionTracker tracker,
        string connectionId,
        Guid? userId)
    {
        var db = CreateDb();
        var clients = new RecordingHubCallerClients();
        var groups = new RecordingGroupManager();
        var hub = new DocumentHub(
            new DocumentAccessService(db),
            new CollaborationRepository(db),
            tracker,
            NullLogger<DocumentHub>.Instance)
        {
            Context = new FakeHubCallerContext(connectionId, userId),
            Clients = clients,
            Groups = groups
        };

        return (hub, clients, groups);
    }

    private (SharingService Service, RecordingHubContext HubContext) CreateSharingStack(
        DocumentConnectionTracker tracker,
        string? failingClientId = null)
    {
        var db = CreateDb();
        var accessService = new DocumentAccessService(db);
        var hubContext = new RecordingHubContext(failingClientId);
        var notifier = new DocumentAccessNotifier(
            accessService,
            tracker,
            hubContext,
            NullLogger<DocumentAccessNotifier>.Instance);
        var sharingService = new SharingService(
            new PermissionRepository(db),
            accessService,
            notifier);

        return (sharingService, hubContext);
    }

    private async Task<Document> CreateDocumentAsync(DocumentVisibility visibility, DocumentRole publicRole)
    {
        var db = CreateDb();
        var doc = new Document
        {
            OwnerId = _ownerId,
            Title = "Hub Security Test Doc",
            Visibility = visibility,
            PublicRole = publicRole
        };
        db.Documents.Add(doc);
        await db.SaveChangesAsync();
        return doc;
    }

    private async Task GrantAsync(Guid documentId, Guid userId, DocumentRole role)
    {
        var db = CreateDb();
        db.DocumentPermissions.Add(new DocumentPermission
        {
            DocumentId = documentId,
            UserId = userId,
            Role = role,
            GrantedById = _ownerId
        });
        await db.SaveChangesAsync();
    }

    private static ApplicationUser CreateUser(Guid id, string displayName, string prefix) => new()
    {
        Id = id,
        Email = $"{prefix}-{id:N}@uni.edu",
        NormalizedEmail = $"{prefix}-{id:N}@UNI.EDU".ToUpperInvariant(),
        UserName = $"{prefix}-{id:N}@uni.edu",
        NormalizedUserName = $"{prefix}-{id:N}@UNI.EDU".ToUpperInvariant(),
        DisplayName = displayName
    };

    private sealed class RecordingLoadRepository(List<string> events, bool shouldThrow) : ICollaborationRepository
    {
        public Task<DocumentState?> LoadAsync(Guid documentId, CancellationToken ct = default)
        {
            events.Add("LoadAsync");
            if (shouldThrow)
            {
                throw new InvalidOperationException("Simulated database failure.");
            }

            return Task.FromResult<DocumentState?>(null);
        }

        public Task<long> AppendAsync(Guid documentId, Guid? actorUserId, byte[] update, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> SaveSnapshotAsync(Guid documentId, byte[] snapshot, long upToSeq, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<string?> GetUserDisplayNameAsync(Guid userId, CancellationToken ct = default) =>
            Task.FromResult<string?>("Owner");
    }

    private sealed record SentMessage(string Target, string Method, object?[] Args);

    private sealed class RecordingClientProxy(
        string target,
        List<SentMessage> messages,
        List<string>? operations = null,
        string? failingTarget = null) : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            if (failingTarget is not null && string.Equals(target, failingTarget, StringComparison.Ordinal))
            {
                throw new IOException("Simulated disconnected client transport.");
            }

            messages.Add(new SentMessage(target, method, args));
            if (operations is not null)
            {
                var payload = args.Length > 0 ? args[0]?.ToString() ?? string.Empty : string.Empty;
                operations.Add($"Send:{target}:{method}:{payload}");
            }

            return Task.CompletedTask;
        }
    }

    private sealed class RecordingHubCallerClients : IHubCallerClients
    {
        public List<SentMessage> SentMessages { get; } = [];

        public IClientProxy All => new RecordingClientProxy("All", SentMessages);
        public IClientProxy Caller => new RecordingClientProxy("Caller", SentMessages);
        public IClientProxy Others => new RecordingClientProxy("Others", SentMessages);

        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) =>
            new RecordingClientProxy("AllExcept", SentMessages);

        public IClientProxy Client(string connectionId) =>
            new RecordingClientProxy($"Client:{connectionId}", SentMessages);

        public IClientProxy Clients(IReadOnlyList<string> connectionIds) =>
            new RecordingClientProxy("Clients", SentMessages);

        public IClientProxy Group(string groupName) =>
            new RecordingClientProxy($"Group:{groupName}", SentMessages);

        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) =>
            new RecordingClientProxy($"GroupExcept:{groupName}", SentMessages);

        public IClientProxy Groups(IReadOnlyList<string> groupNames) =>
            new RecordingClientProxy("Groups", SentMessages);

        public IClientProxy OthersInGroup(string groupName) =>
            new RecordingClientProxy($"OthersInGroup:{groupName}", SentMessages);

        public IClientProxy User(string userId) =>
            new RecordingClientProxy($"User:{userId}", SentMessages);

        public IClientProxy Users(IReadOnlyList<string> userIds) =>
            new RecordingClientProxy("Users", SentMessages);
    }

    private sealed class RecordingGroupManager(List<string>? operations = null) : IGroupManager
    {
        public List<(string ConnectionId, string GroupName)> Added { get; } = [];
        public List<(string ConnectionId, string GroupName)> Removed { get; } = [];

        public Task AddToGroupAsync(
            string connectionId,
            string groupName,
            CancellationToken cancellationToken = default)
        {
            Added.Add((connectionId, groupName));
            operations?.Add($"AddToGroup:{connectionId}:{groupName}");
            return Task.CompletedTask;
        }

        public Task RemoveFromGroupAsync(
            string connectionId,
            string groupName,
            CancellationToken cancellationToken = default)
        {
            Removed.Add((connectionId, groupName));
            operations?.Add($"RemoveFromGroup:{connectionId}:{groupName}");
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingHubContext : IHubContext<DocumentHub>
    {
        public List<string> Operations { get; } = [];
        public List<SentMessage> SentMessages { get; } = [];
        private readonly RecordingHubClients _clients;
        private readonly RecordingGroupManager _groups;

        public RecordingHubContext(string? failingClientId = null)
        {
            var failingTarget = failingClientId is null ? null : $"Client:{failingClientId}";
            _clients = new RecordingHubClients(SentMessages, Operations, failingTarget);
            _groups = new RecordingGroupManager(Operations);
        }

        public IHubClients Clients => _clients;
        public IGroupManager Groups => _groups;

        private sealed class RecordingHubClients(
            List<SentMessage> messages,
            List<string> operations,
            string? failingTarget) : IHubClients
        {
            public IClientProxy All => new RecordingClientProxy("All", messages, operations, failingTarget);

            public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) =>
                new RecordingClientProxy("AllExcept", messages, operations, failingTarget);

            public IClientProxy Client(string connectionId) =>
                new RecordingClientProxy($"Client:{connectionId}", messages, operations, failingTarget);

            public IClientProxy Clients(IReadOnlyList<string> connectionIds) =>
                new RecordingClientProxy("Clients", messages, operations, failingTarget);

            public IClientProxy Group(string groupName) =>
                new RecordingClientProxy($"Group:{groupName}", messages, operations, failingTarget);

            public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) =>
                new RecordingClientProxy($"GroupExcept:{groupName}", messages, operations, failingTarget);

            public IClientProxy Groups(IReadOnlyList<string> groupNames) =>
                new RecordingClientProxy("Groups", messages, operations, failingTarget);

            public IClientProxy User(string userId) =>
                new RecordingClientProxy($"User:{userId}", messages, operations, failingTarget);

            public IClientProxy Users(IReadOnlyList<string> userIds) =>
                new RecordingClientProxy("Users", messages, operations, failingTarget);
        }
    }

    private sealed class FakeHubCallerContext : HubCallerContext
    {
        private readonly ClaimsPrincipal _user;

        public FakeHubCallerContext(string connectionId, Guid? userId)
        {
            ConnectionId = connectionId;
            if (userId.HasValue)
            {
                var identity = new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString())],
                    authenticationType: "TestAuth");
                _user = new ClaimsPrincipal(identity);
                UserIdentifier = userId.Value.ToString();
            }
            else
            {
                _user = new ClaimsPrincipal(new ClaimsIdentity());
            }
        }

        public override string ConnectionId { get; }
        public override string? UserIdentifier { get; }
        public override ClaimsPrincipal? User => _user;
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override IFeatureCollection Features { get; } = new FeatureCollection();
        public override CancellationToken ConnectionAborted => CancellationToken.None;
        public override void Abort() { }
    }
}
