using Api.Common;
using Api.Data;
using Api.Data.Entities;
using Api.Features.Collaboration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Api.Tests.Collaboration;

[Collection(nameof(CollaborationDatabaseFixture))]
public sealed class CollaborationRepositoryTests(
    CollaborationDatabaseFixture fixture)
    : IAsyncLifetime
{
    private readonly IServiceScope _scope = fixture.Factory.Services.CreateScope();
    private readonly Guid _ownerId = Guid.NewGuid();
    private readonly Document _doc = new() { UpdatedAt = DateTimeOffset.UnixEpoch };
    private AppDbContext Db => _scope.ServiceProvider.GetRequiredService<AppDbContext>();
    private CollaborationRepository Repository => new(Db);

    public async Task InitializeAsync()
    {
        Db.Users.Add(new ApplicationUser
        {
            Id = _ownerId,
            DisplayName = "Test editor"
        });

        _doc.OwnerId = _ownerId;
        Db.Documents.Add(_doc);

        await Db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        try
        {
            // Cascade deletes only this test user's documents and edits.
            await Db.Users.Where(u => u.Id == _ownerId).ExecuteDeleteAsync();
        }
        finally
        {
            _scope.Dispose();
        }
    }

    [Fact]
    public async Task Load_DistinguishesEmptyAndMissingDocuments()
    {
        var state = await Repository.LoadAsync(_doc.Id);
        Assert.NotNull(state);
        Assert.Null(state.Snapshot);
        Assert.Empty(state.Updates);
        Assert.Equal(0L, state.LatestSeq);
        var missing = Guid.NewGuid();
        Assert.Null(await Repository.LoadAsync(missing));
        await Assert.ThrowsAsync<NotFoundException>(() => Repository.AppendAsync(missing, null, [1]));
    }

    [Fact]
    public async Task Append_PreservesOrderAndIsolatesDocuments()
    {
        var other = new Document { OwnerId = _ownerId };
        Db.Documents.Add(other);
        await Db.SaveChangesAsync();
        var first = await Repository.AppendAsync(_doc.Id, _ownerId, [0, 255]);
        await Repository.AppendAsync(other.Id, null, [42]);
        var last = await Repository.AppendAsync(_doc.Id, null, [3]);
        Db.ChangeTracker.Clear();

        var state = await Repository.LoadAsync(_doc.Id);
        Assert.NotNull(state);
        Assert.Equal(last, state.LatestSeq);
        Assert.Collection(state.Updates,
            bytes => Assert.Equal(new byte[] { 0, 255 }, bytes),
            bytes => Assert.Equal(new byte[] { 3 }, bytes));
        Assert.Equal(_ownerId, (await Db.DocumentUpdates.SingleAsync(u => u.Id == first)).ActorUserId);
        Assert.Null((await Db.DocumentUpdates.SingleAsync(u => u.Id == last)).ActorUserId);
        Assert.True((await Db.Documents.SingleAsync(d => d.Id == _doc.Id)).UpdatedAt > DateTimeOffset.UnixEpoch);
    }

    [Fact]
    public async Task Load_ReturnsOnlyUpdatesAfterSnapshot()
    {
        var seq = await Repository.AppendAsync(_doc.Id, null, [1]);
        _doc.SnapshotSeq = seq;
        _doc.YjsSnapshot = [9, 8];
        await Db.SaveChangesAsync();

        var baseline = await Repository.LoadAsync(_doc.Id);
        Assert.NotNull(baseline);
        Assert.Empty(baseline.Updates);
        Assert.Equal(seq, baseline.LatestSeq);
        var last = await Repository.AppendAsync(_doc.Id, null, [2]);
        var state = await Repository.LoadAsync(_doc.Id);
        Assert.NotNull(state);
        Assert.Equal(_doc.YjsSnapshot, state.Snapshot);
        Assert.Equal(new byte[] { 2 }, Assert.Single(state.Updates));
        Assert.Equal(last, state.LatestSeq);
    }

    [Fact]
    public async Task Append_RollsBackTimestampOnInvalidActor()
    {
        await Assert.ThrowsAsync<DbUpdateException>(() => Repository.AppendAsync(_doc.Id, Guid.NewGuid(), [1]));
        Db.ChangeTracker.Clear();
        Assert.Equal(DateTimeOffset.UnixEpoch, (await Db.Documents.SingleAsync(d => d.Id == _doc.Id)).UpdatedAt);
        Assert.False(await Db.DocumentUpdates.AnyAsync(u => u.DocumentId == _doc.Id));
    }

    [Fact]
    public async Task ConcurrentWriters_KeepBothEditsInSequenceOrder()
    {
        using var secondScope = fixture.Factory.Services.CreateScope();
        var second = new CollaborationRepository(secondScope.ServiceProvider.GetRequiredService<AppDbContext>());
        var ids = await Task.WhenAll(
            Repository.AppendAsync(_doc.Id, _ownerId, [1]),
            second.AppendAsync(_doc.Id, null, [2]));

        Assert.NotEqual(ids[0], ids[1]);
        var state = await Repository.LoadAsync(_doc.Id);
        Assert.NotNull(state);
        Assert.Equal(ids.Max(), state.LatestSeq);
        var expected = ids[0] < ids[1] ? new byte[] { 1, 2 } : new byte[] { 2, 1 };
        Assert.Equal(expected, state.Updates.Select(bytes => Assert.Single(bytes)).ToArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(262145)]
    public async Task Append_RejectsInvalidSizes(int size)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            Repository.AppendAsync(_doc.Id, null, new byte[size]));
        Assert.False(await Db.DocumentUpdates.AnyAsync(u => u.DocumentId == _doc.Id));
    }
}
