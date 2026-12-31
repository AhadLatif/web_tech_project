using Api.Common;
using Api.Data.Entities;
using Api.Features.Collaboration;
using Api.Features.Sharing;
using Xunit;

namespace Api.Tests.Sharing;

public sealed class SharingServiceTests
{
    private readonly Guid _ownerId = Guid.CreateVersion7();
    private readonly Guid _editorId = Guid.CreateVersion7();
    private readonly Guid _viewerId = Guid.CreateVersion7();
    private readonly Guid _outsiderId = Guid.CreateVersion7();
    private readonly Guid _docId = Guid.CreateVersion7();

    [Fact]
    public async Task GetSharingAsync_AsOwner_ReturnsVisibilityAndCollaborators()
    {
        var (service, _, _) = CreateFixture();

        var result = await service.GetSharingAsync(_ownerId, _docId);

        Assert.Equal("Private", result.Visibility);
        Assert.Equal("None", result.PublicRole);
        Assert.Equal(2, result.Permissions.Count);
        Assert.Contains(result.Permissions, p => p.UserId == _editorId && p.Role == "Editor");
        Assert.Contains(result.Permissions, p => p.UserId == _viewerId && p.Role == "Viewer");
    }

    [Theory]
    [InlineData("Editor")]
    [InlineData("Viewer")]
    [InlineData("Outsider")]
    public async Task ManageSharing_AsNonOwner_ThrowsForbiddenException(string actor)
    {
        var (service, _, notifier) = CreateFixture();
        var callerId = actor switch
        {
            "Editor" => _editorId,
            "Viewer" => _viewerId,
            _ => _outsiderId
        };

        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetSharingAsync(callerId, _docId));
        await Assert.ThrowsAsync<ForbiddenException>(() => service.UpdateVisibilityAsync(
            callerId,
            _docId,
            new UpdateVisibilityRequest { Visibility = "Public", PublicRole = "Viewer" }));
        await Assert.ThrowsAsync<ForbiddenException>(() => service.UpsertPermissionAsync(
            callerId,
            _docId,
            new UpsertPermissionRequest { Email = "outsider@uni.edu", Role = "Viewer" }));
        await Assert.ThrowsAsync<ForbiddenException>(() => service.RemovePermissionAsync(callerId, _docId, _viewerId));

        Assert.Empty(notifier.SyncedDocuments);
        Assert.Empty(notifier.SyncedUsers);
    }

    [Fact]
    public async Task ManageSharing_WhenDocumentDoesNotExist_ThrowsNotFoundException()
    {
        var (service, _, _) = CreateFixture();
        var missingDocId = Guid.CreateVersion7();

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetSharingAsync(_ownerId, missingDocId));
        await Assert.ThrowsAsync<NotFoundException>(() => service.UpdateVisibilityAsync(
            _ownerId,
            missingDocId,
            new UpdateVisibilityRequest { Visibility = "Public", PublicRole = "Viewer" }));
        await Assert.ThrowsAsync<NotFoundException>(() => service.UpsertPermissionAsync(
            _ownerId,
            missingDocId,
            new UpsertPermissionRequest { Email = "outsider@uni.edu", Role = "Viewer" }));
        await Assert.ThrowsAsync<NotFoundException>(() => service.RemovePermissionAsync(_ownerId, missingDocId, _viewerId));
    }

    [Theory]
    [InlineData("Public", "Viewer")]
    [InlineData("Public", "Editor")]
    [InlineData("Private", "None")]
    public async Task UpdateVisibilityAsync_ValidCombinations_PersistsAndReturnsUpdatedState(
        string visibility,
        string publicRole)
    {
        var (service, repo, notifier) = CreateFixture();

        var result = await service.UpdateVisibilityAsync(
            _ownerId,
            _docId,
            new UpdateVisibilityRequest { Visibility = visibility, PublicRole = publicRole });

        Assert.Equal(visibility, result.Visibility);
        Assert.Equal(publicRole, result.PublicRole);
        Assert.Equal(visibility, repo.Document.Visibility.ToString());
        Assert.Equal(publicRole, repo.Document.PublicRole.ToString());
        Assert.Contains(_docId, notifier.SyncedDocuments);
    }

    [Theory]
    [InlineData("Private", "Viewer")]
    [InlineData("Private", "Editor")]
    [InlineData("Public", "None")]
    [InlineData("Unlisted", "Viewer")]
    [InlineData("Public", "Admin")]
    public async Task UpdateVisibilityAsync_InvalidCombinations_ThrowsDomainValidationException(
        string visibility,
        string publicRole)
    {
        var (service, _, notifier) = CreateFixture();

        await Assert.ThrowsAsync<DomainValidationException>(() => service.UpdateVisibilityAsync(
            _ownerId,
            _docId,
            new UpdateVisibilityRequest { Visibility = visibility, PublicRole = publicRole }));

        Assert.Empty(notifier.SyncedDocuments);
    }

    [Fact]
    public async Task UpsertPermissionAsync_NewUserAndRoleUpgrade_CreatesThenUpdatesPermission()
    {
        var (service, _, notifier) = CreateFixture();

        var created = await service.UpsertPermissionAsync(
            _ownerId,
            _docId,
            new UpsertPermissionRequest { Email = "  outsider@uni.edu ", Role = "Viewer" });

        Assert.Equal(_outsiderId, created.UserId);
        Assert.Equal("Viewer", created.Role);

        var updated = await service.UpsertPermissionAsync(
            _ownerId,
            _docId,
            new UpsertPermissionRequest { Email = "OUTSIDER@UNI.EDU", Role = "Editor" });

        Assert.Equal(_outsiderId, updated.UserId);
        Assert.Equal("Editor", updated.Role);
        Assert.Equal(2, notifier.SyncedUsers.Count(entry => entry == (_docId, _outsiderId)));
    }

    [Fact]
    public async Task UpsertPermissionAsync_InvitingOwnerOrInvalidRoleOrUnknownEmail_RejectsCleanly()
    {
        var (service, _, _) = CreateFixture();

        await Assert.ThrowsAsync<DomainValidationException>(() => service.UpsertPermissionAsync(
            _ownerId,
            _docId,
            new UpsertPermissionRequest { Email = "owner@uni.edu", Role = "Editor" }));

        await Assert.ThrowsAsync<DomainValidationException>(() => service.UpsertPermissionAsync(
            _ownerId,
            _docId,
            new UpsertPermissionRequest { Email = "outsider@uni.edu", Role = "None" }));

        await Assert.ThrowsAsync<NotFoundException>(() => service.UpsertPermissionAsync(
            _ownerId,
            _docId,
            new UpsertPermissionRequest { Email = "nobody@uni.edu", Role = "Viewer" }));
    }

    [Fact]
    public async Task RemovePermissionAsync_ValidCollaborator_RemovesRowAndRejectsMissingOrOwner()
    {
        var (service, repo, notifier) = CreateFixture();

        await service.RemovePermissionAsync(_ownerId, _docId, _viewerId);
        Assert.DoesNotContain(repo.Document.Permissions, p => p.UserId == _viewerId);
        Assert.Contains((_docId, _viewerId), notifier.SyncedUsers);

        // Removing the same user a second time returns NotFoundException (404).
        await Assert.ThrowsAsync<NotFoundException>(() => service.RemovePermissionAsync(_ownerId, _docId, _viewerId));

        // Owner cannot be removed via collaborator permissions.
        await Assert.ThrowsAsync<DomainValidationException>(() => service.RemovePermissionAsync(_ownerId, _docId, _ownerId));
    }

    private (SharingService Service, InMemoryPermissionRepository Repo, FakeDocumentAccessNotifier Notifier) CreateFixture()
    {
        var owner = CreateUser(_ownerId, "owner@uni.edu", "Ali Owner");
        var editor = CreateUser(_editorId, "editor@uni.edu", "Sara Editor");
        var viewer = CreateUser(_viewerId, "viewer@uni.edu", "Bilal Viewer");
        var outsider = CreateUser(_outsiderId, "outsider@uni.edu", "Zain Outsider");

        var doc = new Document
        {
            Id = _docId,
            Title = "Sprint Notes",
            OwnerId = _ownerId,
            Owner = owner,
            Visibility = DocumentVisibility.Private,
            PublicRole = DocumentRole.None
        };

        doc.Permissions.Add(new DocumentPermission
        {
            DocumentId = _docId,
            UserId = _editorId,
            User = editor,
            Role = DocumentRole.Editor,
            GrantedById = _ownerId
        });

        doc.Permissions.Add(new DocumentPermission
        {
            DocumentId = _docId,
            UserId = _viewerId,
            User = viewer,
            Role = DocumentRole.Viewer,
            GrantedById = _ownerId
        });

        var repo = new InMemoryPermissionRepository(doc, [owner, editor, viewer, outsider]);
        var access = new FakeAccessService(doc);
        var notifier = new FakeDocumentAccessNotifier();
        return (new SharingService(repo, access, notifier), repo, notifier);
    }

    private static ApplicationUser CreateUser(Guid id, string email, string displayName) => new()
    {
        Id = id,
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        UserName = email,
        DisplayName = displayName
    };
}

// Lightweight in-memory repository used by both SharingServiceTests and SharingEndpointTests.
internal sealed class InMemoryPermissionRepository : IPermissionRepository
{
    public Document Document { get; }
    private readonly Dictionary<string, ApplicationUser> _usersByNormalizedEmail;

    public InMemoryPermissionRepository(Document document, IEnumerable<ApplicationUser> users)
    {
        Document = document;
        _usersByNormalizedEmail = users.ToDictionary(u => u.NormalizedEmail!, StringComparer.Ordinal);
    }

    public Task<Document?> GetDocumentWithPermissionsAsync(Guid documentId, CancellationToken ct = default) =>
        Task.FromResult(documentId == Document.Id ? Document : null);

    public Task<Document?> GetDocumentAsync(Guid documentId, CancellationToken ct = default) =>
        Task.FromResult(documentId == Document.Id ? Document : null);

    public Task<ApplicationUser?> FindUserByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        Task.FromResult(_usersByNormalizedEmail.GetValueOrDefault(normalizedEmail));

    public Task UpdateVisibilityAsync(
        Document document,
        DocumentVisibility visibility,
        DocumentRole publicRole,
        CancellationToken ct = default)
    {
        document.Visibility = visibility;
        document.PublicRole = publicRole;
        document.UpdatedAt = DateTimeOffset.UtcNow;
        return Task.CompletedTask;
    }

    public Task<DocumentPermission> UpsertPermissionAsync(
        Guid documentId,
        Guid userId,
        DocumentRole role,
        Guid grantedById,
        CancellationToken ct = default)
    {
        var existing = Document.Permissions.FirstOrDefault(p => p.DocumentId == documentId && p.UserId == userId);
        if (existing is not null)
        {
            existing.Role = role;
            existing.GrantedById = grantedById;
            return Task.FromResult(existing);
        }

        var user = _usersByNormalizedEmail.Values.First(u => u.Id == userId);
        var permission = new DocumentPermission
        {
            DocumentId = documentId,
            UserId = userId,
            User = user,
            Role = role,
            GrantedById = grantedById
        };

        Document.Permissions.Add(permission);
        return Task.FromResult(permission);
    }

    public Task<bool> RemovePermissionAsync(Guid documentId, Guid userId, CancellationToken ct = default)
    {
        var existing = Document.Permissions.FirstOrDefault(p => p.DocumentId == documentId && p.UserId == userId);
        if (existing is null)
        {
            return Task.FromResult(false);
        }

        Document.Permissions.Remove(existing);
        return Task.FromResult(true);
    }
}

// Mirrors DocumentAccessService precedence for unit/endpoint tests without requiring a live PostgreSQL server.
internal sealed class FakeAccessService(Document document) : IDocumentAccessService
{
    public Task<EffectiveRole> GetEffectiveRoleAsync(Guid? userId, Guid documentId, CancellationToken ct = default)
    {
        if (documentId != document.Id)
        {
            return Task.FromResult(EffectiveRole.None);
        }

        if (userId == document.OwnerId)
        {
            return Task.FromResult(EffectiveRole.Owner);
        }

        if (userId.HasValue)
        {
            var perm = document.Permissions.FirstOrDefault(p => p.UserId == userId.Value);
            if (perm is not null)
            {
                if (perm.Role == DocumentRole.Editor)
                {
                    return Task.FromResult(EffectiveRole.Editor);
                }

                return Task.FromResult(
                    document.Visibility == DocumentVisibility.Public && document.PublicRole == DocumentRole.Editor
                        ? EffectiveRole.Editor
                        : EffectiveRole.Viewer);
            }
        }

        if (document.Visibility == DocumentVisibility.Public)
        {
            return Task.FromResult(document.PublicRole switch
            {
                DocumentRole.Editor => EffectiveRole.Editor,
                DocumentRole.Viewer => EffectiveRole.Viewer,
                _ => EffectiveRole.None
            });
        }

        return Task.FromResult(EffectiveRole.None);
    }
}

internal sealed class FakeDocumentAccessNotifier : IDocumentAccessNotifier
{
    public List<(Guid DocumentId, Guid UserId)> SyncedUsers { get; } = [];
    public List<Guid> SyncedDocuments { get; } = [];

    public Task SyncUserAccessAsync(Guid documentId, Guid userId, CancellationToken ct = default)
    {
        SyncedUsers.Add((documentId, userId));
        return Task.CompletedTask;
    }

    public Task SyncDocumentAccessAsync(Guid documentId, CancellationToken ct = default)
    {
        SyncedDocuments.Add(documentId);
        return Task.CompletedTask;
    }
}

