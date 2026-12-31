using Api.Common;
using Api.Data;
using Api.Data.Entities;
using Api.Features.Collaboration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Api.Tests.Collaboration;

[Collection(nameof(CollaborationDatabaseFixture))]
public sealed class SaveSnapshotTests(
    CollaborationDatabaseFixture fixture)
    : IAsyncLifetime
{
    private readonly IServiceScope _scope = fixture.Factory.Services.CreateScope();
    private readonly Guid _ownerId = Guid.CreateVersion7();
    private readonly Document _doc = new() { Title = "Compaction Doc" };

    private AppDbContext Db => _scope.ServiceProvider.GetRequiredService<AppDbContext>();
    private CollaborationRepository Repository => new(Db);

    public async Task InitializeAsync()
    {
        Db.Users.Add(new ApplicationUser
        {
            Id = _ownerId,
            DisplayName = "Compaction Owner"
        });

        _doc.OwnerId = _ownerId;
        Db.Documents.Add(_doc);
        await Db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        try
        {
            await Db.Users.Where(u => u.Id == _ownerId).ExecuteDeleteAsync();
        }
        finally
        {
            _scope.Dispose();
        }
    }

    [Fact]
    public async Task SaveSnapshot_CompactsSnapshotAndDeletesCoveredUpdatesAtomically()
    {
        var s1 = await Repository.AppendAsync(_doc.Id, _ownerId, [1, 1]);
        var s2 = await Repository.AppendAsync(_doc.Id, _ownerId, [2, 2]);
        var s3 = await Repository.AppendAsync(_doc.Id, _ownerId, [3, 3]);

        var compacted = await Repository.SaveSnapshotAsync(_doc.Id, [9, 9, 9], s2);

        Assert.True(compacted);
        Db.ChangeTracker.Clear();

        var persistedDoc = await Db.Documents.AsNoTracking().SingleAsync(d => d.Id == _doc.Id);
        Assert.Equal(new byte[] { 9, 9, 9 }, persistedDoc.YjsSnapshot);
        Assert.Equal(s2, persistedDoc.SnapshotSeq);

        var remainingIds = await Db.DocumentUpdates
            .AsNoTracking()
            .Where(u => u.DocumentId == _doc.Id)
            .Select(u => u.Id)
            .ToListAsync();
        Assert.Equal([s3], remainingIds);

        var state = await Repository.LoadAsync(_doc.Id);
        Assert.NotNull(state);
        Assert.Equal(new byte[] { 9, 9, 9 }, state.Snapshot);
        Assert.Equal(new byte[] { 3, 3 }, Assert.Single(state.Updates));
        Assert.Equal(s3, state.LatestSeq);
    }

    [Fact]
    public async Task SaveSnapshot_StaleOrDuplicateUpToSeq_SkipsWithoutRegressingSnapshot()
    {
        var s1 = await Repository.AppendAsync(_doc.Id, _ownerId, [1]);
        var s2 = await Repository.AppendAsync(_doc.Id, _ownerId, [2]);

        Assert.True(await Repository.SaveSnapshotAsync(_doc.Id, [20, 20], s2));
        Assert.False(await Repository.SaveSnapshotAsync(_doc.Id, [10, 10], s1));
        Assert.False(await Repository.SaveSnapshotAsync(_doc.Id, [10, 10], s2));

        Db.ChangeTracker.Clear();
        var persistedDoc = await Db.Documents.AsNoTracking().SingleAsync(d => d.Id == _doc.Id);
        Assert.Equal(new byte[] { 20, 20 }, persistedDoc.YjsSnapshot);
        Assert.Equal(s2, persistedDoc.SnapshotSeq);
    }

    [Fact]
    public async Task SaveSnapshot_UpToSeqBeyondLatestPersistedUpdate_ThrowsAndLeavesDatabaseUnchanged()
    {
        var s1 = await Repository.AppendAsync(_doc.Id, _ownerId, [1]);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            Repository.SaveSnapshotAsync(_doc.Id, [9], s1 + 100));

        Db.ChangeTracker.Clear();
        var persistedDoc = await Db.Documents.AsNoTracking().SingleAsync(d => d.Id == _doc.Id);
        Assert.Null(persistedDoc.YjsSnapshot);
        Assert.Equal(0L, persistedDoc.SnapshotSeq);
        Assert.True(await Db.DocumentUpdates.AnyAsync(u => u.DocumentId == _doc.Id && u.Id == s1));
    }

    [Fact]
    public async Task SaveSnapshot_IsolatedPerDocument()
    {
        var otherDoc = new Document { OwnerId = _ownerId, Title = "Other Doc" };
        Db.Documents.Add(otherDoc);
        await Db.SaveChangesAsync();

        var docSeq = await Repository.AppendAsync(_doc.Id, _ownerId, [1]);
        var otherSeq = await Repository.AppendAsync(otherDoc.Id, _ownerId, [7]);

        Assert.True(await Repository.SaveSnapshotAsync(_doc.Id, [99], docSeq));

        Assert.False(await Db.DocumentUpdates.AnyAsync(u => u.DocumentId == _doc.Id));
        Assert.True(await Db.DocumentUpdates.AnyAsync(u => u.DocumentId == otherDoc.Id && u.Id == otherSeq));
    }

    [Fact]
    public async Task SaveSnapshot_MissingDocument_ThrowsNotFoundException()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            Repository.SaveSnapshotAsync(Guid.CreateVersion7(), [1], 1));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(CollaborationRepository.MaxSnapshotBytes + 1, 1)]
    [InlineData(1, -1)]
    public async Task SaveSnapshot_InvalidArguments_ThrowsArgumentOutOfRangeException(int size, long upToSeq)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            Repository.SaveSnapshotAsync(_doc.Id, new byte[size], upToSeq));
    }

    [Fact]
    public async Task SaveSnapshot_ConcurrentWithAppend_PreservesNewUpdateWithoutDeadlock()
    {
        var s1 = await Repository.AppendAsync(_doc.Id, _ownerId, [1]);
        var s2 = await Repository.AppendAsync(_doc.Id, _ownerId, [2]);

        using var secondScope = fixture.Factory.Services.CreateScope();
        var secondRepo = new CollaborationRepository(secondScope.ServiceProvider.GetRequiredService<AppDbContext>());

        var snapshotTask = Repository.SaveSnapshotAsync(_doc.Id, [9, 9], s2);
        var appendTask = secondRepo.AppendAsync(_doc.Id, _ownerId, [3]);

        await Task.WhenAll(snapshotTask, appendTask);

        Assert.True(await snapshotTask);
        var s3 = await appendTask;
        Assert.True(s3 > s2);

        Db.ChangeTracker.Clear();
        var state = await Repository.LoadAsync(_doc.Id);
        Assert.NotNull(state);
        Assert.Equal(new byte[] { 9, 9 }, state.Snapshot);
        Assert.Equal(new byte[] { 3 }, Assert.Single(state.Updates));
        Assert.Equal(s3, state.LatestSeq);
    }

    [Fact]
    public async Task SaveSnapshot_CompetingConcurrentCompactors_NeverRegressToOlderSnapshot()
    {
        var s1 = await Repository.AppendAsync(_doc.Id, _ownerId, [1]);
        var s2 = await Repository.AppendAsync(_doc.Id, _ownerId, [2]);

        using var secondScope = fixture.Factory.Services.CreateScope();
        var secondRepo = new CollaborationRepository(secondScope.ServiceProvider.GetRequiredService<AppDbContext>());

        await Task.WhenAll(
            Repository.SaveSnapshotAsync(_doc.Id, [11], s1),
            secondRepo.SaveSnapshotAsync(_doc.Id, [22], s2));

        Db.ChangeTracker.Clear();
        var persistedDoc = await Db.Documents.AsNoTracking().SingleAsync(d => d.Id == _doc.Id);
        Assert.Equal(s2, persistedDoc.SnapshotSeq);
        Assert.Equal(new byte[] { 22 }, persistedDoc.YjsSnapshot);
    }
}

