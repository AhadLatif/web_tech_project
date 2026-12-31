using Api.Data.Entities;
using Api.Features.Collaboration;
using Xunit;

namespace Api.Tests.Collaboration;

public sealed class DocumentConnectionTrackerTests
{
    [Fact]
    public void TrackAndUntrack_SupportsMultipleTabsAnonymousGuestsAndMultipleDocs()
    {
        var tracker = new DocumentConnectionTracker();
        var docA = Guid.CreateVersion7();
        var docB = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();

        tracker.Track(docA, "conn-user-1", userId, EffectiveRole.Editor);
        tracker.Track(docA, "conn-user-2", userId, EffectiveRole.Editor);
        tracker.Track(docA, "conn-guest", userId: null, EffectiveRole.Viewer);
        tracker.Track(docB, "conn-user-1", userId, EffectiveRole.Owner);

        Assert.Equal(3, tracker.GetConnections(docA).Count);
        Assert.Equal(2, tracker.GetUserConnections(docA, userId).Count);
        Assert.Single(tracker.GetConnections(docB));
        Assert.True(tracker.TryGetRole(docA, "conn-user-1", out var trackedRole));
        Assert.Equal(EffectiveRole.Editor, trackedRole);

        tracker.UpdateRole(docA, "conn-user-1", EffectiveRole.Viewer);
        Assert.True(tracker.TryGetRole(docA, "conn-user-1", out trackedRole));
        Assert.Equal(EffectiveRole.Viewer, trackedRole);

        tracker.Untrack(docA, "conn-user-2");
        Assert.Single(tracker.GetUserConnections(docA, userId));
        Assert.False(tracker.TryGetRole(docA, "conn-user-2", out _));

        var disconnectedFrom = tracker.UntrackConnection("conn-user-1");
        Assert.Equal(2, disconnectedFrom.Count);
        Assert.Contains(docA, disconnectedFrom);
        Assert.Contains(docB, disconnectedFrom);

        Assert.Empty(tracker.GetUserConnections(docA, userId));
        Assert.Single(tracker.GetConnections(docA));
        Assert.Empty(tracker.GetConnections(docB));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Track_RejectsBlankConnectionId(string badConnectionId)
    {
        var tracker = new DocumentConnectionTracker();

        Assert.Throws<ArgumentException>(() =>
            tracker.Track(Guid.CreateVersion7(), badConnectionId, null, EffectiveRole.Viewer));
    }

    [Fact]
    public async Task ConcurrentOperations_OnDisjointAndSharedConnections_RemainThreadSafe()
    {
        var tracker = new DocumentConnectionTracker();
        var docId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();

        var tasks = Enumerable.Range(0, 100).Select(i => Task.Run(() =>
        {
            var connId = i % 5 == 0 ? "shared-conn" : $"conn-{i}";
            tracker.Track(docId, connId, i % 2 == 0 ? userId : null, EffectiveRole.Editor);
            tracker.UpdateRole(docId, connId, EffectiveRole.Viewer);
            _ = tracker.TryGetRole(docId, connId, out _);
            _ = tracker.GetConnections(docId);
            tracker.UntrackConnection(connId);
        }));

        await Task.WhenAll(tasks);

        Assert.Empty(tracker.GetConnections(docId));
    }

    [Fact]
    public async Task AcquireDocumentGateAsync_SerializesCallersForSameDocument()
    {
        var tracker = new DocumentConnectionTracker();
        var docId = Guid.CreateVersion7();
        var active = 0;
        var maxConcurrent = 0;

        var tasks = Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
        {
            await using (await tracker.AcquireDocumentGateAsync(docId))
            {
                var now = Interlocked.Increment(ref active);
                maxConcurrent = Math.Max(maxConcurrent, now);
                await Task.Delay(2);
                Interlocked.Decrement(ref active);
            }
        }));

        await Task.WhenAll(tasks);

        Assert.Equal(1, maxConcurrent);
    }
}
