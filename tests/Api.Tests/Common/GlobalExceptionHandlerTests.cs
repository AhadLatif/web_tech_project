using System.Text.Json;
using Api.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Api.Tests.Common;

public sealed class GlobalExceptionHandlerTests
{
    [Fact]
    public async Task TryHandleAsync_DomainValidationExceptionWithFieldErrors_Returns400ValidationProblemDetails()
    {
        var handler = CreateHandler(Environments.Production);
        var context = CreateHttpContext();
        var exception = new DomainValidationException(
            "Validation failed.",
            new Dictionary<string, string[]> { ["email"] = ["Email is required."] });

        var handled = await handler.TryHandleAsync(context, exception, CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);

        var body = await ReadBodyAsync<ValidationProblemDetails>(context);
        Assert.NotNull(body);
        Assert.Equal("Validation Failed", body.Title);
        Assert.Equal("Validation failed.", body.Detail);
        Assert.Equal(["Email is required."], body.Errors["email"]);
    }

    [Theory]
    [MemberData(nameof(DomainExceptionCases))]
    public async Task TryHandleAsync_DomainException_MapsToExpectedStatusAndProblemDetails(
        DomainException exception,
        int expectedStatus,
        string expectedTitle)
    {
        var handler = CreateHandler(Environments.Production);
        var context = CreateHttpContext();

        var handled = await handler.TryHandleAsync(context, exception, CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(expectedStatus, context.Response.StatusCode);

        var body = await ReadBodyAsync<ProblemDetails>(context);
        Assert.NotNull(body);
        Assert.Equal(expectedStatus, body.Status);
        Assert.Equal(expectedTitle, body.Title);
        Assert.Equal(exception.Message, body.Detail);
    }

    [Fact]
    public async Task TryHandleAsync_UnhandledExceptionInProduction_Returns500WithoutLeakingDetails()
    {
        var handler = CreateHandler(Environments.Production);
        var context = CreateHttpContext();
        var exception = new InvalidOperationException("Sensitive SQL error detail");

        var handled = await handler.TryHandleAsync(context, exception, CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);

        var body = await ReadBodyAsync<ProblemDetails>(context);
        Assert.NotNull(body);
        Assert.Equal("Internal Server Error", body.Title);
        Assert.Equal("An unexpected error occurred.", body.Detail);
        Assert.DoesNotContain("Sensitive SQL", body.Detail);
    }

    [Fact]
    public async Task TryHandleAsync_UnhandledExceptionInDevelopment_IncludesExceptionMessage()
    {
        var handler = CreateHandler(Environments.Development);
        var context = CreateHttpContext();
        var exception = new InvalidOperationException("Debug detail");

        var handled = await handler.TryHandleAsync(context, exception, CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);

        var body = await ReadBodyAsync<ProblemDetails>(context);
        Assert.NotNull(body);
        Assert.Equal("Debug detail", body.Detail);
    }

    public static TheoryData<DomainException, int, string> DomainExceptionCases => new()
    {
        { new DomainValidationException("Invalid role."), StatusCodes.Status400BadRequest, "Validation Failed" },
        { new ForbiddenException("Owner required."), StatusCodes.Status403Forbidden, "Forbidden" },
        { new NotFoundException("Document missing."), StatusCodes.Status404NotFound, "Not Found" },
        { new ConflictException("Already invited."), StatusCodes.Status409Conflict, "Conflict" }
    };

    private static GlobalExceptionHandler CreateHandler(string environmentName) =>
        new(NullLogger<GlobalExceptionHandler>.Instance, new FakeHostEnvironment(environmentName));

    private static DefaultHttpContext CreateHttpContext()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/documents/test/permissions";
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static async Task<T?> ReadBodyAsync<T>(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return await JsonSerializer.DeserializeAsync<T>(
            context.Response.Body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }

    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Api.Tests";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

