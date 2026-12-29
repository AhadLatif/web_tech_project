using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Api.Common;
using Api.Data.Entities;
using Api.Features.Sharing;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Api.Tests.Sharing;

// Verifies the real ASP.NET Core HTTP pipeline for SharingController:
// [Authorize] 401 handling, routing, JSON DTOs, and GlobalExceptionHandler RFC 7807 ProblemDetails mapping.
public sealed class SharingEndpointTests
{
    private const string TestUserHeader = "X-Test-UserId";

    [Fact]
    public async Task GetSharing_Unauthenticated_Returns401Unauthorized()
    {
        using var fixture = new SharingApiFactory();
        var client = fixture.CreateClient();

        var response = await client.GetAsync($"/api/documents/{fixture.DocId}/sharing");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SharingFlow_AsOwner_ReturnsExpectedDtosAndStatusCodes()
    {
        using var fixture = new SharingApiFactory();
        var client = fixture.CreateAuthenticatedClient(fixture.OwnerId);

        var initial = await client.GetFromJsonAsync<SharingSettingsDto>($"/api/documents/{fixture.DocId}/sharing");
        Assert.NotNull(initial);
        Assert.Equal("Private", initial.Visibility);
        Assert.Equal("None", initial.PublicRole);

        var visResponse = await client.PutAsJsonAsync(
            $"/api/documents/{fixture.DocId}/visibility",
            new UpdateVisibilityRequest { Visibility = "Public", PublicRole = "Viewer" });
        Assert.Equal(HttpStatusCode.OK, visResponse.StatusCode);
        var visBody = await visResponse.Content.ReadFromJsonAsync<VisibilityResponseDto>();
        Assert.Equal("Public", visBody?.Visibility);
        Assert.Equal("Viewer", visBody?.PublicRole);

        var inviteResponse = await client.PostAsJsonAsync(
            $"/api/documents/{fixture.DocId}/permissions",
            new UpsertPermissionRequest { Email = "sara@uni.edu", Role = "Editor" });
        Assert.Equal(HttpStatusCode.OK, inviteResponse.StatusCode);
        var permission = await inviteResponse.Content.ReadFromJsonAsync<PermissionDto>();
        Assert.Equal(fixture.CollaboratorId, permission?.UserId);
        Assert.Equal("Editor", permission?.Role);

        var deleteResponse = await client.DeleteAsync(
            $"/api/documents/{fixture.DocId}/permissions/{fixture.CollaboratorId}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
    }

    [Fact]
    public async Task UpdateVisibility_AsNonOwner_Returns403ProblemDetails()
    {
        using var fixture = new SharingApiFactory();
        var client = fixture.CreateAuthenticatedClient(fixture.CollaboratorId);

        var response = await client.PutAsJsonAsync(
            $"/api/documents/{fixture.DocId}/visibility",
            new UpdateVisibilityRequest { Visibility = "Public", PublicRole = "Viewer" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Forbidden", problem?.Title);
    }

    [Fact]
    public async Task UpdateVisibility_PrivateWithViewerRole_Returns400ValidationProblemDetails()
    {
        using var fixture = new SharingApiFactory();
        var client = fixture.CreateAuthenticatedClient(fixture.OwnerId);

        var response = await client.PutAsJsonAsync(
            $"/api/documents/{fixture.DocId}/visibility",
            new UpdateVisibilityRequest { Visibility = "Private", PublicRole = "Viewer" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Equal("Validation Failed", problem?.Title);
        Assert.True(problem?.Errors.ContainsKey("publicRole"));
    }

    private sealed class SharingApiFactory : WebApplicationFactory<Program>
    {
        public Guid OwnerId { get; } = Guid.CreateVersion7();
        public Guid CollaboratorId { get; } = Guid.CreateVersion7();
        public Guid DocId { get; } = Guid.CreateVersion7();

        private readonly InMemoryPermissionRepository _repository;
        private readonly FakeAccessService _accessService;

        public SharingApiFactory()
        {
            var owner = new ApplicationUser
            {
                Id = OwnerId,
                Email = "owner@uni.edu",
                NormalizedEmail = "OWNER@UNI.EDU",
                UserName = "owner@uni.edu",
                DisplayName = "Ali Owner"
            };
            var collaborator = new ApplicationUser
            {
                Id = CollaboratorId,
                Email = "sara@uni.edu",
                NormalizedEmail = "SARA@UNI.EDU",
                UserName = "sara@uni.edu",
                DisplayName = "Sara Editor"
            };
            var document = new Document
            {
                Id = DocId,
                Title = "Sprint Notes",
                OwnerId = OwnerId,
                Owner = owner,
                Visibility = DocumentVisibility.Private,
                PublicRole = DocumentRole.None
            };

            _repository = new InMemoryPermissionRepository(document, [owner, collaborator]);
            _accessService = new FakeAccessService(document);
        }

        public HttpClient CreateAuthenticatedClient(Guid userId)
        {
            var client = CreateClient();
            client.DefaultRequestHeaders.Add(TestUserHeader, userId.ToString());
            return client;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["SeedDevData"] = "false"
                });
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPermissionRepository>();
                services.RemoveAll<IDocumentAccessService>();
                services.AddSingleton<IPermissionRepository>(_repository);
                services.AddSingleton<IDocumentAccessService>(_accessService);

                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                    options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            });
        }
    }

    // Test-only authentication handler that signs in requests carrying X-Test-UserId.
    // Exists strictly inside Api.Tests and is never registered in production code.
    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "TestAuth";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue(TestUserHeader, out var values) ||
                string.IsNullOrWhiteSpace(values.FirstOrDefault()))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var claims = new[] { new Claim(ClaimTypes.NameIdentifier, values.First()!) };
            var identity = new ClaimsIdentity(claims, SchemeName);
            var principal = new ClaimsPrincipal(identity);
            var ticket = new AuthenticationTicket(principal, SchemeName);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}

