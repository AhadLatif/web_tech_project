using Api.Common;
using Api.Data;
using Api.Data.Entities;
using Api.Tests.Collaboration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Api.Tests.Sharing;

// Verifies all 9 rows of the Google Docs access-control matrix in docs/security.md
// against the real PostgreSQL-backed DocumentAccessService.
[Collection(nameof(CollaborationDatabaseFixture))]
public sealed class DocumentAccessServiceTests(
    CollaborationDatabaseFixture fixture)
    : IAsyncLifetime
{
    private readonly IServiceScope _scope = fixture.Factory.Services.CreateScope();
    private readonly Guid _ownerId = Guid.CreateVersion7();
    private readonly Guid _editorId = Guid.CreateVersion7();
    private readonly Guid _viewerId = Guid.CreateVersion7();
    private readonly Guid _outsiderId = Guid.CreateVersion7();
    private readonly Guid _revokedUserId = Guid.CreateVersion7();

    private AppDbContext Db => _scope.ServiceProvider.GetRequiredService<AppDbContext>();
    private DocumentAccessService AccessService => new(Db);

    public async Task InitializeAsync()
    {
        Db.Users.AddRange(
            CreateUser(_ownerId, "Owner"),
            CreateUser(_editorId, "Invited Editor"),
            CreateUser(_viewerId, "Invited Viewer"),
            CreateUser(_outsiderId, "Signed-in Outsider"),
            CreateUser(_revokedUserId, "Revoked User"));

        await Db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        try
        {
            var userIds = new[] { _ownerId, _editorId, _viewerId, _outsiderId, _revokedUserId };
            await Db.Users.Where(u => userIds.Contains(u.Id)).ExecuteDeleteAsync();
        }
        finally
        {
            _scope.Dispose();
        }
    }

    [Fact]
    public async Task MatrixRow1_Owner_ReturnsOwner()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);

        var role = await AccessService.GetEffectiveRoleAsync(_ownerId, doc.Id);

        Assert.Equal(EffectiveRole.Owner, role);
    }

    [Fact]
    public async Task MatrixRow2_InvitedEditor_ReturnsEditor()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        await GrantAsync(doc.Id, _editorId, DocumentRole.Editor);

        var role = await AccessService.GetEffectiveRoleAsync(_editorId, doc.Id);

        Assert.Equal(EffectiveRole.Editor, role);
    }

    [Fact]
    public async Task MatrixRow3_InvitedViewer_ReturnsViewer()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        await GrantAsync(doc.Id, _viewerId, DocumentRole.Viewer);

        var role = await AccessService.GetEffectiveRoleAsync(_viewerId, doc.Id);

        Assert.Equal(EffectiveRole.Viewer, role);
    }

    [Fact]
    public async Task MatrixRow4_SignedInUserWithPublicViewerLink_ReturnsViewer()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Public, DocumentRole.Viewer);

        var role = await AccessService.GetEffectiveRoleAsync(_outsiderId, doc.Id);

        Assert.Equal(EffectiveRole.Viewer, role);
    }

    [Fact]
    public async Task MatrixRow5_SignedInUserWithPublicEditorLink_ReturnsEditor()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Public, DocumentRole.Editor);

        var role = await AccessService.GetEffectiveRoleAsync(_outsiderId, doc.Id);

        Assert.Equal(EffectiveRole.Editor, role);
    }

    [Fact]
    public async Task MatrixRow6_AnonymousVisitorWithPublicViewerLink_ReturnsViewer()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Public, DocumentRole.Viewer);

        var role = await AccessService.GetEffectiveRoleAsync(userId: null, doc.Id);

        Assert.Equal(EffectiveRole.Viewer, role);
    }

    [Fact]
    public async Task MatrixRow7_AnonymousVisitorWithPublicEditorLink_ReturnsEditor()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Public, DocumentRole.Editor);

        var role = await AccessService.GetEffectiveRoleAsync(userId: null, doc.Id);

        Assert.Equal(EffectiveRole.Editor, role);
    }

    [Fact]
    public async Task MatrixRow8_AnonymousVisitorWithPrivateDoc_ReturnsNone()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);

        var role = await AccessService.GetEffectiveRoleAsync(userId: null, doc.Id);

        Assert.Equal(EffectiveRole.None, role);
    }

    [Fact]
    public async Task MatrixRow9_RevokedUserOnPrivateDoc_ReturnsNone()
    {
        var doc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        await GrantAsync(doc.Id, _revokedUserId, DocumentRole.Editor);

        Assert.Equal(EffectiveRole.Editor, await AccessService.GetEffectiveRoleAsync(_revokedUserId, doc.Id));

        await Db.DocumentPermissions
            .Where(p => p.DocumentId == doc.Id && p.UserId == _revokedUserId)
            .ExecuteDeleteAsync();

        var roleAfterRevoke = await AccessService.GetEffectiveRoleAsync(_revokedUserId, doc.Id);

        Assert.Equal(EffectiveRole.None, roleAfterRevoke);
    }

    [Fact]
    public async Task PrecedenceAndFailClosedEdges_BehaveCorrectly()
    {
        var publicEditorDoc = await CreateDocumentAsync(DocumentVisibility.Public, DocumentRole.Editor);
        await GrantAsync(publicEditorDoc.Id, _viewerId, DocumentRole.Viewer);

        // An invited Viewer on a Public-Editor document must not get less access than an anonymous visitor.
        Assert.Equal(EffectiveRole.Editor, await AccessService.GetEffectiveRoleAsync(_viewerId, publicEditorDoc.Id));

        // Explicit Editor invite beats Public-Viewer link.
        var publicViewerDoc = await CreateDocumentAsync(DocumentVisibility.Public, DocumentRole.Viewer);
        await GrantAsync(publicViewerDoc.Id, _editorId, DocumentRole.Editor);
        Assert.Equal(EffectiveRole.Editor, await AccessService.GetEffectiveRoleAsync(_editorId, publicViewerDoc.Id));

        // Never-invited signed-in outsider on a Private doc fails closed to None.
        var privateDoc = await CreateDocumentAsync(DocumentVisibility.Private, DocumentRole.None);
        Assert.Equal(EffectiveRole.None, await AccessService.GetEffectiveRoleAsync(_outsiderId, privateDoc.Id));

        // Owner always retains Owner precedence even when the document is Public.
        Assert.Equal(EffectiveRole.Owner, await AccessService.GetEffectiveRoleAsync(_ownerId, publicEditorDoc.Id));

        // Missing documents fail closed to None.
        Assert.Equal(EffectiveRole.None, await AccessService.GetEffectiveRoleAsync(_ownerId, Guid.CreateVersion7()));
    }

    private async Task<Document> CreateDocumentAsync(DocumentVisibility visibility, DocumentRole publicRole)
    {
        var doc = new Document
        {
            OwnerId = _ownerId,
            Title = "Matrix Test Doc",
            Visibility = visibility,
            PublicRole = publicRole
        };
        Db.Documents.Add(doc);
        await Db.SaveChangesAsync();
        return doc;
    }

    private async Task GrantAsync(Guid documentId, Guid userId, DocumentRole role)
    {
        Db.DocumentPermissions.Add(new DocumentPermission
        {
            DocumentId = documentId,
            UserId = userId,
            Role = role,
            GrantedById = _ownerId
        });
        await Db.SaveChangesAsync();
    }

    private static ApplicationUser CreateUser(Guid id, string displayName) => new()
    {
        Id = id,
        Email = $"{id:N}@uni.edu",
        NormalizedEmail = $"{id:N}@UNI.EDU",
        UserName = $"{id:N}@uni.edu",
        NormalizedUserName = $"{id:N}@UNI.EDU",
        DisplayName = displayName
    };
}

