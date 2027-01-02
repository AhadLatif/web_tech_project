using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Api.Data.Entities;
using Api.Features.Auth;
using Api.Tests.Collaboration;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Api.Tests.Auth;

[Collection(nameof(CollaborationDatabaseFixture))]
public sealed class AuthEndpointTests : IAsyncLifetime
{
    private readonly TestApiFactory _factory;
    private readonly HttpClient _client;
    private readonly List<Guid> _createdUserIds = [];

    public AuthEndpointTests(CollaborationDatabaseFixture fixture)
    {
        _ = fixture;

        _factory = new TestApiFactory();

        _client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false
            });
    }

    [Fact]
    public async Task Register_CreatesUserAndSendsVerificationEmail()
    {
        var email = NewEmail();

        var response = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("Test User", email, "Password123"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Single(_factory.EmailSender.SentEmails);

        var user = await FindUserAsync(email);

        Assert.NotNull(user);
        Assert.False(user.EmailConfirmed);
    }

    [Fact]
    public async Task Register_DuplicateEmail_ReturnsConflict()
    {
        var email = NewEmail();

        var request = new RegisterRequest(
            "Test User", email, "Password123");

        var first = await _client.PostAsJsonAsync(
            "/api/auth/register", request);

        var second = await _client.PostAsJsonAsync(
            "/api/auth/register", request);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Login_UnverifiedUser_WrongPasswordReturnsUnauthorized()
    {
        var email = NewEmail();
        await CreateUserAsync(email, confirmed: false);

        var response = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, "WrongPassword123"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_UnverifiedUser_CorrectPasswordReturnsForbidden()
    {
        var email = NewEmail();
        await CreateUserAsync(email, confirmed: false);

        var response = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, "Password123"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task VerifyEmail_InvalidToken_ReturnsBadRequest()
    {
        var email = NewEmail();
        var user = await CreateUserAsync(email, confirmed: false);

        var response = await _client.PostAsJsonAsync(
            "/api/auth/verify-email",
            new VerifyEmailRequest(
                user.Id.ToString(),
                "invalid-token"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task VerifyEmail_ValidToken_ConfirmsEmail()
    {
        var email = NewEmail();

        var registration = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("Test User", email, "Password123"));

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        var sentEmail = Assert.Single(_factory.EmailSender.SentEmails);
        var link = ExtractVerificationLink(sentEmail.HtmlBody);

        var uri = new Uri(link);
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);

        var userId = query["userId"];
        var token = query["token"];

        Assert.False(string.IsNullOrWhiteSpace(userId));
        Assert.False(string.IsNullOrWhiteSpace(token));

        var response = await _client.PostAsJsonAsync(
            "/api/auth/verify-email",
            new VerifyEmailRequest(userId!, token!));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var user = await FindUserAsync(email);

        Assert.NotNull(user);
        Assert.True(user.EmailConfirmed);
    }

    [Fact]
    public async Task Login_VerifiedUser_ReturnsUserAndAuthenticationCookie()
    {
        var email = NewEmail();
        var user = await CreateUserAsync(email, confirmed: true);

        var response = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, "Password123"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.Contains(
            response.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith("webtech.auth="));

        var result = await response.Content.ReadFromJsonAsync<UserDto>();

        Assert.NotNull(result);
        Assert.Equal(user.Id, result.Id);
        Assert.Equal(email, result.Email);
    }

    [Fact]
    public async Task Me_WithoutAuthentication_ReturnsUnauthorized()
    {
        var response = await _client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_AfterLogin_ReturnsCurrentUser()
    {
        var email = NewEmail();
        var user = await CreateUserAsync(email, confirmed: true);

        var login = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, "Password123"));

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var response = await _client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<UserDto>();

        Assert.NotNull(result);
        Assert.Equal(user.Id, result.Id);
    }

    [Fact]
    public async Task Logout_AuthenticatedUser_WithTrustedOriginAndHeader_ReturnsNoContent()
    {
        var email = NewEmail();
        await CreateUserAsync(email, confirmed: true);

        var login = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, "Password123"));

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var logoutRequest = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/auth/logout");
        logoutRequest.Headers.Add("Origin", "http://localhost:5173");
        logoutRequest.Headers.Add("X-Requested-With", "XMLHttpRequest");

        var logout = await _client.SendAsync(logoutRequest);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var me = await _client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Logout_WithoutTrustedOriginAndHeader_ReturnsForbidden()
    {
        var email = NewEmail();
        await CreateUserAsync(email, confirmed: true);

        var login = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, "Password123"));

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var logout = await _client.PostAsync("/api/auth/logout", null);

        Assert.Equal(HttpStatusCode.Forbidden, logout.StatusCode);

        var me = await _client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Register_ExceedsIpLimit_ReturnsTooManyRequests()
    {
        HttpResponseMessage? lastResponse = null;

        for (var i = 0; i < 6; i++)
        {
            lastResponse = await _client.PostAsJsonAsync(
                "/api/auth/register",
                new RegisterRequest("Test User", NewEmail(), "weak"));
        }

        Assert.NotNull(lastResponse);
        Assert.Equal(HttpStatusCode.TooManyRequests, lastResponse.StatusCode);
    }

    [Fact]
    public async Task Login_ExceedsIpLimit_ReturnsTooManyRequests()
    {
        HttpResponseMessage? lastResponse = null;

        for (var i = 0; i < 11; i++)
        {
            lastResponse = await _client.PostAsJsonAsync(
                "/api/auth/login",
                new LoginRequest(NewEmail(), "WrongPassword123"));
        }

        Assert.NotNull(lastResponse);
        Assert.Equal(HttpStatusCode.TooManyRequests, lastResponse.StatusCode);
    }

    [Fact]
    public async Task Login_FiveFailedAttempts_LocksOutUser()
    {
        var email = NewEmail();
        var user = await CreateUserAsync(email, confirmed: true);

        for (var i = 0; i < 5; i++)
        {
            var response = await _client.PostAsJsonAsync(
                "/api/auth/login",
                new LoginRequest(email, "WrongPassword123"));

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        await using var scope = _factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();
        var refreshedUser = await userManager.FindByIdAsync(user.Id.ToString());

        Assert.NotNull(refreshedUser);
        Assert.True(await userManager.IsLockedOutAsync(refreshedUser));

        var lockedLogin = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, "Password123"));

        Assert.Equal(HttpStatusCode.Unauthorized, lockedLogin.StatusCode);
    }

    [Fact]
    public async Task ResendVerification_ExceedsLimit_ReturnsTooManyRequests()
    {
        var request = new ResendVerificationRequest(NewEmail());

        HttpResponseMessage? lastResponse = null;

        for (var i = 0; i < 4; i++)
        {
            lastResponse = await _client.PostAsJsonAsync(
                "/api/auth/resend-verification",
                request);
        }

        Assert.NotNull(lastResponse);

        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            lastResponse.StatusCode);
    }

    [Fact]
    public async Task GoogleLogin_WhenSchemeNotConfigured_ReturnsServiceUnavailable()
    {
        var response = await _client.GetAsync(
            "/api/auth/google/login");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    private async Task<ApplicationUser> CreateUserAsync(
        string email,
        bool confirmed)
    {
        await using var scope = _factory.Services.CreateAsyncScope();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            DisplayName = "Test User",
            EmailConfirmed = confirmed,
            LockoutEnabled = true
        };

        var result = await userManager.CreateAsync(
            user,
            "Password123");

        Assert.True(
            result.Succeeded,
            string.Join(
                "; ",
                result.Errors.Select(error => error.Description)));

        _createdUserIds.Add(user.Id);

        return user;
    }

    private async Task<ApplicationUser?> FindUserAsync(string email)
    {
        await using var scope = _factory.Services.CreateAsyncScope();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        return await userManager.FindByEmailAsync(email);
    }

    private static string NewEmail() =>
        $"auth-{Guid.NewGuid():N}@example.com";

    private static string ExtractVerificationLink(string html)
    {
        var match = Regex.Match(
            html,
            "href=\"([^\"]+)\"",
            RegexOptions.IgnoreCase);

        Assert.True(
            match.Success,
            "Verification link was not found.");

        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    public async Task DisposeAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        // Include accounts created through the register endpoint.
        foreach (var sent in _factory.EmailSender.SentEmails)
        {
            var registered = await userManager.FindByEmailAsync(sent.ToEmail);

            if (registered is not null)
            {
                _createdUserIds.Add(registered.Id);
            }
        }

        foreach (var id in _createdUserIds.Distinct())
        {
            var user = await userManager.FindByIdAsync(id.ToString());

            if (user is not null)
            {
                await userManager.DeleteAsync(user);
            }
        }

        _client.Dispose();
        await _factory.DisposeAsync();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    private sealed class TestApiFactory : WebApplicationFactory<Program>
    {
        public FakeEmailSender EmailSender { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");

            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["SeedDevData"] = "false"
                    });
            });

            builder.ConfigureTestServices(services =>
            {
                // Independent of any Google secrets on the machine running the tests.
                services.RemoveAll<IAuthenticationSchemeProvider>();
                services.AddSingleton<IAuthenticationSchemeProvider, NoGoogleSchemeProvider>();

                services.RemoveAll<IEmailSender>();

                services.AddSingleton(EmailSender);

                services.AddSingleton<IEmailSender>(
                    provider =>
                        provider.GetRequiredService<FakeEmailSender>());
            });
        }
    }

    private sealed class NoGoogleSchemeProvider(IOptions<AuthenticationOptions> options)
        : AuthenticationSchemeProvider(options)
    {
        public override Task<AuthenticationScheme?> GetSchemeAsync(string name) =>
            name == "Google"
                ? Task.FromResult<AuthenticationScheme?>(null)
                : base.GetSchemeAsync(name);
    }

    public sealed class FakeEmailSender : IEmailSender
    {
        private readonly ConcurrentQueue<SentEmail> _sentEmails = new();

        public IReadOnlyCollection<SentEmail> SentEmails =>
            _sentEmails.ToArray();

        public Task SendAsync(
            string toEmail,
            string displayName,
            string subject,
            string htmlBody,
            CancellationToken cancellationToken)
        {
            _sentEmails.Enqueue(
                new SentEmail(
                    toEmail,
                    displayName,
                    subject,
                    htmlBody));

            return Task.CompletedTask;
        }
    }

    public sealed record SentEmail(
        string ToEmail,
        string DisplayName,
        string Subject,
        string HtmlBody);
}
