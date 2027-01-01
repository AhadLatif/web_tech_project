using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Api.Data;
using Api.Data.Entities;
using Api.Features.Documents;
using Api.Tests.Collaboration;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Api.Tests.Documents;

[Collection(nameof(CollaborationDatabaseFixture))]
public sealed class DocumentEndpointTests : IAsyncLifetime
{
    private const string UserHeader = "X-Test-UserId";

    private readonly WebApplicationFactory<Program> _factory;
    private readonly Guid _ownerId = Guid.CreateVersion7();
    private readonly Guid _editorId = Guid.CreateVersion7();
    private readonly Guid _viewerId = Guid.CreateVersion7();
    private readonly Guid _outsiderId = Guid.CreateVersion7();
    private readonly Guid _privateId = Guid.CreateVersion7();
    private readonly Guid _publicViewerId = Guid.CreateVersion7();
    private readonly Guid _publicEditorId = Guid.CreateVersion7();

    public DocumentEndpointTests(CollaborationDatabaseFixture fixture)
    {
        _factory = fixture.Factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                    options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                    options.DefaultForbidScheme = TestAuthHandler.SchemeName;
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(
                    TestAuthHandler.SchemeName, _ => { });
            });
        });
    }

    public async Task InitializeAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        db.Users.AddRange(
            new ApplicationUser { Id = _ownerId, DisplayName = "Owner" },
            new ApplicationUser { Id = _editorId, DisplayName = "Editor" },
            new ApplicationUser { Id = _viewerId, DisplayName = "Viewer" },
            new ApplicationUser { Id = _outsiderId, DisplayName = "Outsider" });

        db.Documents.AddRange(
            new Document { Id = _privateId, OwnerId = _ownerId },
            new Document
            {
                Id = _publicViewerId,
                OwnerId = _ownerId,
                Visibility = DocumentVisibility.Public,
                PublicRole = DocumentRole.Viewer
            },
            new Document
            {
                Id = _publicEditorId,
                OwnerId = _ownerId,
                Visibility = DocumentVisibility.Public,
                PublicRole = DocumentRole.Editor
            });

        db.DocumentPermissions.AddRange(
            new DocumentPermission
            {
                DocumentId = _privateId,
                UserId = _editorId,
                Role = DocumentRole.Editor
            },
            new DocumentPermission
            {
                DocumentId = _privateId,
                UserId = _viewerId,
                Role = DocumentRole.Viewer
            });

        await db.SaveChangesAsync();
    }

    private HttpClient Client(Guid? userId = null)
    {
        var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        if (userId.HasValue)
        {
            client.DefaultRequestHeaders.Add(UserHeader, userId.Value.ToString());
        }

        return client;
    }

    [Fact]
    public async Task Anonymous_ProtectedEndpoints_Return401()
    {
        using var client = Client();

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/documents/owned")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/documents/shared")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/documents", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync($"/api/documents/{_privateId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PatchAsJsonAsync(
                $"/api/documents/{_publicEditorId}",
                new { title = "Changed" })).StatusCode);
    }

    [Theory]
    [InlineData(false, "Viewer")]
    [InlineData(true, "Editor")]
    public async Task Anonymous_PublicDocument_ReturnsRole(bool editor, string role)
    {
        using var client = Client();
        var id = editor ? _publicEditorId : _publicViewerId;

        var document = await client.GetFromJsonAsync<DocumentDetailDto>(
            $"/api/documents/{id}");

        Assert.Equal(role, document?.EffectiveRole);
    }

    [Fact]
    public async Task Outsider_PrivateDocument_Returns403()
    {
        using var client = Client(_outsiderId);
        var response = await client.GetAsync($"/api/documents/{_privateId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal(403, problem?.Status);
    }

    [Fact]
    public async Task Viewer_CannotRenameOrDelete()
    {
        using var client = Client(_viewerId);

        var rename = await client.PatchAsJsonAsync(
            $"/api/documents/{_privateId}", new { title = "Changed" });
        var delete = await client.DeleteAsync($"/api/documents/{_privateId}");

        Assert.Equal(HttpStatusCode.Forbidden, rename.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        var problem = await rename.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal(403, problem?.Status);
    }

    [Fact]
    public async Task Editor_CanRenameButCannotDelete()
    {
        using var client = Client(_editorId);

        var rename = await client.PatchAsJsonAsync(
            $"/api/documents/{_privateId}", new { title = "Updated" });
        var delete = await client.DeleteAsync($"/api/documents/{_privateId}");

        Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
    }

    [Fact]
    public async Task Owner_CanCreateAndDelete()
    {
        using var client = Client(_ownerId);

        var created = await client.PostAsJsonAsync("/api/documents", new { });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.NotNull(created.Headers.Location);

        var document = await created.Content.ReadFromJsonAsync<DocumentDetailDto>();
        Assert.NotNull(document);
        Assert.Equal("Untitled Document", document.Title);

        var deleted = await client.DeleteAsync($"/api/documents/{document.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var missing = await client.GetAsync($"/api/documents/{document.Id}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Rename_InvalidTitle_Returns400(string title)
    {
        using var client = Client(_ownerId);

        var response = await client.PatchAsJsonAsync(
            $"/api/documents/{_privateId}", new { title });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.Contains(problem.Errors.Keys,
            key => string.Equals(key, "title", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RevokedViewer_PrivateDocument_Returns403()
    {
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.DocumentPermissions
                .Where(p => p.DocumentId == _privateId && p.UserId == _viewerId)
                .ExecuteDeleteAsync();
        }

        using var client = Client(_viewerId);
        var response = await client.GetAsync($"/api/documents/{_privateId}");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal(403, problem?.Status);
    }

    [Fact]
    public async Task Owner_EmptyPostBody_CreatesDefaultDocument()
    {
        using var client = Client(_ownerId);
        using var content = new StringContent("", System.Text.Encoding.UTF8, "application/json");
        var response = await client.PostAsync("/api/documents", content);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var document = await response.Content.ReadFromJsonAsync<DocumentDetailDto>();
        Assert.NotNull(document);
        Assert.Equal("Untitled Document", document.Title);
    }

    [Fact]
    public async Task Rename_TitleOver200Characters_ReturnsValidationProblem()
    {
        using var client = Client(_ownerId);
        var response = await client.PatchAsJsonAsync(
            $"/api/documents/{_privateId}", new { title = new string('x', 201) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.Contains(problem.Errors.Keys,
            key => string.Equals(key, "title", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Rename_PreservesCollaborationSnapshot()
    {
        byte[] snapshot = [1, 2, 3, 4];
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Documents.Where(d => d.Id == _privateId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(d => d.YjsSnapshot, snapshot));
        }

        using var client = Client(_ownerId);
        var response = await client.PatchAsJsonAsync(
            $"/api/documents/{_privateId}", new { title = "Renamed" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await using var verifyScope = _factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var saved = await verifyDb.Documents.AsNoTracking()
            .Where(d => d.Id == _privateId)
            .Select(d => d.YjsSnapshot)
            .SingleAsync();
        Assert.Equal(snapshot, saved);
    }

    [Fact]
    public async Task Shared_PublicEditorWithViewerInvite_UsesEditorRole()
    {
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.DocumentPermissions.Add(new DocumentPermission
            {
                DocumentId = _publicEditorId,
                UserId = _viewerId,
                Role = DocumentRole.Viewer
            });
            await db.SaveChangesAsync();
        }

        using var client = Client(_viewerId);
        var shared = await client.GetFromJsonAsync<List<SharedDocumentSummaryDto>>(
            "/api/documents/shared");
        Assert.NotNull(shared);
        var document = Assert.Single(shared, d => d.Id == _publicEditorId);
        Assert.Equal("Editor", document.EffectiveRole);

        var detail = await client.GetFromJsonAsync<DocumentDetailDto>(
            $"/api/documents/{_publicEditorId}");
        Assert.Equal(document.EffectiveRole, detail?.EffectiveRole);
    }

    public async Task DisposeAsync()
    {
        try
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Delete only the accounts created by this test and their documents.
            await db.Users.Where(u =>
                u.Id == _ownerId || u.Id == _editorId ||
                u.Id == _viewerId || u.Id == _outsiderId)
                .ExecuteDeleteAsync();
        }
        finally
        {
            await _factory.DisposeAsync();
        }
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "DocumentTestAuth";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue(UserHeader, out var value) ||
                !Guid.TryParse(value.ToString(), out var userId))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var identity = new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, userId.ToString())], SchemeName);

            var ticket = new AuthenticationTicket(
                new ClaimsPrincipal(identity), SchemeName);

            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
