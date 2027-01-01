using Api.Common;
using Api.Data;
using Api.Data.Entities;
using Api.Features.Documents;
using Api.Tests.Collaboration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Api.Tests.Documents;

[Collection(nameof(CollaborationDatabaseFixture))]
public sealed class DocumentDatabaseTests(
    CollaborationDatabaseFixture fixture) : IAsyncLifetime
{
    private readonly Guid _ownerId = Guid.CreateVersion7();
    private readonly Guid _editorId = Guid.CreateVersion7();
    private AsyncServiceScope _scope;

    private AppDbContext Db =>
        _scope.ServiceProvider.GetRequiredService<AppDbContext>();

    private IDocumentService Service =>
        _scope.ServiceProvider.GetRequiredService<IDocumentService>();

    public async Task InitializeAsync()
    {
        _scope = fixture.Factory.Services.CreateAsyncScope();

        Db.Users.AddRange(
            new ApplicationUser
            {
                Id = _ownerId,
                DisplayName = "Test Owner"
            },
            new ApplicationUser
            {
                Id = _editorId,
                DisplayName = "Test Editor"
            });

        await Db.SaveChangesAsync();
    }

    [Fact]
    public async Task Documents_CanBeCreatedListedAndRenamed()
    {
        var document = await Service.CreateAsync(_ownerId, "Project Notes");
        Assert.Equal("Owner", document.EffectiveRole);

        Db.DocumentPermissions.Add(new DocumentPermission
        {
            DocumentId = document.Id,
            UserId = _editorId,
            Role = DocumentRole.Editor,
            GrantedById = _ownerId
        });

        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        var owned = await Service.GetOwnedAsync(_ownerId);
        Assert.Contains(owned, d => d.Id == document.Id);

        var shared = await Service.GetSharedAsync(_editorId);
        Assert.Contains(shared, d =>
            d.Id == document.Id && d.EffectiveRole == "Editor");

        var renamed = await Service.RenameAsync(
            _editorId, document.Id, "Updated Notes");

        Assert.Equal("Updated Notes", renamed.Title);

        Db.ChangeTracker.Clear();

        var saved = await Db.Documents
            .AsNoTracking()
            .SingleAsync(d => d.Id == document.Id);

        Assert.Equal("Updated Notes", saved.Title);
    }

    [Fact]
    public async Task OnlyOwnerCanDeleteDocument()
    {
        var document = await Service.CreateAsync(_ownerId, null);

        Db.DocumentPermissions.Add(new DocumentPermission
        {
            DocumentId = document.Id,
            UserId = _editorId,
            Role = DocumentRole.Editor,
            GrantedById = _ownerId
        });

        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            Service.DeleteAsync(_editorId, document.Id));

        Assert.True(await Db.Documents.AnyAsync(d => d.Id == document.Id));

        await Service.DeleteAsync(_ownerId, document.Id);

        Assert.False(await Db.Documents.AnyAsync(d => d.Id == document.Id));
    }

    public async Task DisposeAsync()
    {
        try
        {
            await Db.Users
                .Where(u => u.Id == _ownerId || u.Id == _editorId)
                .ExecuteDeleteAsync();
        }
        finally
        {
            await _scope.DisposeAsync();
        }
    }
}
