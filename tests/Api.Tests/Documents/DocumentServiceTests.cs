using Api.Common;
using Api.Data.Entities;
using Api.Features.Collaboration;
using Api.Features.Documents;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Api.Tests.Documents;

public sealed class DocumentServiceTests
{
    private readonly FakeDocumentAccessNotifier _notifier = new();

    private DocumentService CreateService(
        FakeDocumentRepository repository, EffectiveRole role) =>
        new(
            repository,
            new FakeAccessService(role),
            _notifier,
            NullLogger<DocumentService>.Instance);

    [Theory]
    [InlineData(EffectiveRole.Editor)]
    [InlineData(EffectiveRole.Viewer)]
    [InlineData(EffectiveRole.None)]
    public async Task DeleteAsync_NonOwner_IsForbidden(EffectiveRole role)
    {
        var repository = new FakeDocumentRepository();
        var service = CreateService(repository, role);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            service.DeleteAsync(Guid.NewGuid(), repository.Document.Id));

        Assert.False(repository.Deleted);
        Assert.Empty(_notifier.SyncedDocuments);
    }

    [Fact]
    public async Task DeleteAsync_Owner_DeletesDocument()
    {
        var repository = new FakeDocumentRepository();
        var service = CreateService(repository, EffectiveRole.Owner);

        await service.DeleteAsync(Guid.NewGuid(), repository.Document.Id);

        Assert.True(repository.Deleted);
        Assert.Equal(repository.Document.Id, Assert.Single(_notifier.SyncedDocuments));
    }

    [Fact]
    public async Task GetAsync_Owner_ReturnsDocument()
    {
        var repository = new FakeDocumentRepository();
        var service = CreateService(repository, EffectiveRole.Owner);

        var result = await service.GetAsync(Guid.NewGuid(), repository.Document.Id);

        Assert.Equal(repository.Document.Id, result.Id);
        Assert.Equal("Original title", result.Title);
        Assert.Equal("Owner", result.EffectiveRole);
    }

    [Fact]
    public async Task GetAsync_NoAccess_IsForbidden()
    {
        var repository = new FakeDocumentRepository();
        var service = CreateService(repository, EffectiveRole.None);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            service.GetAsync(Guid.NewGuid(), repository.Document.Id));
    }

    [Fact]
    public async Task CreateAsync_NoTitle_UsesDefaultTitle()
    {
        var repository = new FakeDocumentRepository();
        var service = CreateService(repository, EffectiveRole.Owner);

        var result = await service.CreateAsync(Guid.NewGuid(), null);

        Assert.Equal("Untitled Document", result.Title);
    }

    [Fact]
    public async Task RenameAsync_Editor_UpdatesTitle()
    {
        var repository = new FakeDocumentRepository();
        var service = CreateService(repository, EffectiveRole.Editor);

        var result = await service.RenameAsync(
            Guid.NewGuid(), repository.Document.Id, " Updated title ");

        Assert.Equal("Updated title", result.Title);
        Assert.Equal("Updated title", repository.Document.Title);
    }

    [Fact]
    public async Task RenameAsync_Viewer_IsForbidden()
    {
        var repository = new FakeDocumentRepository();
        var service = CreateService(repository, EffectiveRole.Viewer);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            service.RenameAsync(Guid.NewGuid(), repository.Document.Id, "New title"));

        Assert.Equal("Original title", repository.Document.Title);
    }

    [Fact]
    public async Task RenameAsync_EmptyTitle_IsRejected()
    {
        var repository = new FakeDocumentRepository();
        var service = CreateService(repository, EffectiveRole.Owner);

        var error = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.RenameAsync(Guid.NewGuid(), repository.Document.Id, "   "));

        Assert.NotNull(error.Errors);
        Assert.True(error.Errors.ContainsKey("title"));
        Assert.Equal("Original title", repository.Document.Title);
    }

    private sealed class FakeAccessService(EffectiveRole role)
        : IDocumentAccessService
    {
        public Task<EffectiveRole> GetEffectiveRoleAsync(
            Guid? userId, Guid documentId, CancellationToken ct = default)
        {
            return Task.FromResult(role);
        }
    }

    private sealed class FakeDocumentAccessNotifier : IDocumentAccessNotifier
    {
        public List<Guid> SyncedDocuments { get; } = [];

        public Task SyncDocumentAccessAsync(
            Guid documentId, CancellationToken ct = default)
        {
            SyncedDocuments.Add(documentId);
            return Task.CompletedTask;
        }

        public Task SyncUserAccessAsync(
            Guid documentId, Guid userId, CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class FakeDocumentRepository : IDocumentRepository
    {
        public Document Document { get; private set; } =
            new() { Title = "Original title" };

        public bool Deleted { get; private set; }

        public Task<Document?> GetByIdAsync(
            Guid id, CancellationToken ct = default)
        {
            return Task.FromResult<Document?>(
                !Deleted && id == Document.Id ? Document : null);
        }

        public Task<DocumentMetadata?> GetMetadataAsync(
            Guid id, CancellationToken ct = default)
        {
            DocumentMetadata? metadata = !Deleted && id == Document.Id
                ? new DocumentMetadata(
                    Document.Id,
                    Document.Title,
                    Document.OwnerId,
                    "Test Owner",
                    Document.Visibility,
                    Document.PublicRole,
                    Document.CreatedAt,
                    Document.UpdatedAt)
                : null;

            return Task.FromResult(metadata);
        }

        public Task<IReadOnlyList<DocumentSummaryDto>> GetOwnedAsync(
            Guid userId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<SharedDocumentMetadata>> GetSharedAsync(
            Guid userId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task AddAsync(Document document, CancellationToken ct = default)
        {
            Document = document;
            return Task.CompletedTask;
        }

        public Task SaveAsync(CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task DeleteAsync(Document document, CancellationToken ct = default)
        {
            Deleted = true;
            return Task.CompletedTask;
        }
    }
}
