using Api.Common;
using Api.Data.Entities;
using Api.Features.Documents;
using Xunit;

namespace Api.Tests.Documents;

public sealed class DocumentServiceTests
{
    [Theory]
    [InlineData(EffectiveRole.Editor)]
    [InlineData(EffectiveRole.Viewer)]
    [InlineData(EffectiveRole.None)]
    public async Task DeleteAsync_NonOwner_IsForbidden(EffectiveRole role)
    {
        var repository = new FakeDocumentRepository();
        var service = new DocumentService(repository, new FakeAccessService(role));

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            service.DeleteAsync(Guid.NewGuid(), repository.Document.Id));

        Assert.False(repository.Deleted);
    }

    [Fact]
    public async Task DeleteAsync_Owner_DeletesDocument()
    {
        var repository = new FakeDocumentRepository();
        var service = new DocumentService(
            repository, new FakeAccessService(EffectiveRole.Owner));

        await service.DeleteAsync(Guid.NewGuid(), repository.Document.Id);

        Assert.True(repository.Deleted);
    }

    [Fact]
    public async Task RenameAsync_Viewer_IsForbidden()
    {
        var repository = new FakeDocumentRepository();
        var service = new DocumentService(
            repository, new FakeAccessService(EffectiveRole.Viewer));

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            service.RenameAsync(Guid.NewGuid(), repository.Document.Id, "New title"));

        Assert.Equal("Original title", repository.Document.Title);
    }

    [Fact]
    public async Task RenameAsync_EmptyTitle_IsRejected()
    {
        var repository = new FakeDocumentRepository();
        var service = new DocumentService(
            repository, new FakeAccessService(EffectiveRole.Owner));

        await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.RenameAsync(Guid.NewGuid(), repository.Document.Id, "   "));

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

    private sealed class FakeDocumentRepository : IDocumentRepository
    {
        public Document Document { get; } = new() { Title = "Original title" };
        public bool Deleted { get; private set; }

        public Task<Document?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            return Task.FromResult<Document?>(id == Document.Id ? Document : null);
        }

        public Task DeleteAsync(Document document, CancellationToken ct = default)
        {
            Deleted = true;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Document>> GetOwnedAsync(
            Guid userId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Document>> GetSharedAsync(
            Guid userId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task AddAsync(Document document, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task SaveAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
