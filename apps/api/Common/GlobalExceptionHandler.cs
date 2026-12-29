using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Api.Common;

// Central HTTP error boundary. Converts expected domain failures into consistent RFC 7807
// ProblemDetails responses and ensures unexpected bugs never leak stack traces or SQL details.
public sealed class GlobalExceptionHandler(
    ILogger<GlobalExceptionHandler> logger,
    IHostEnvironment environment) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // Expected operational failures: map to the right HTTP status without leaking transport
        // concerns into services, and log at Warning level since these are not server crashes.
        if (exception is DomainException domainException)
        {
            var (statusCode, title) = domainException switch
            {
                DomainValidationException => (StatusCodes.Status400BadRequest, "Validation Failed"),
                ForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden"),
                NotFoundException => (StatusCodes.Status404NotFound, "Not Found"),
                ConflictException => (StatusCodes.Status409Conflict, "Conflict"),
                _ => (StatusCodes.Status400BadRequest, "Bad Request")
            };

            logger.LogWarning(
                "Domain exception ({ExceptionType}) on {Method} {Path}: {Message}",
                domainException.GetType().Name,
                httpContext.Request.Method,
                httpContext.Request.Path,
                domainException.Message);

            httpContext.Response.StatusCode = statusCode;

            // Preserve field-level validation details when provided so the frontend can highlight exact inputs.
            if (domainException is DomainValidationException { Errors.Count: > 0 } validationException)
            {
                var validationProblem = new ValidationProblemDetails(
                    validationException.Errors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value))
                {
                    Status = statusCode,
                    Title = title,
                    Detail = validationException.Message
                };

                await httpContext.Response.WriteAsJsonAsync(validationProblem, cancellationToken);
                return true;
            }

            var domainProblem = new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = domainException.Message
            };

            await httpContext.Response.WriteAsJsonAsync(domainProblem, cancellationToken);
            return true;
        }

        // Unexpected programmer/infrastructure failure: log full details on the server,
        // but hide internal error messages in production to avoid leaking implementation state.
        logger.LogError(
            exception,
            "Unhandled exception on {Method} {Path}",
            httpContext.Request.Method,
            httpContext.Request.Path);

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "Internal Server Error",
            Detail = environment.IsDevelopment()
                ? exception.Message
                : "An unexpected error occurred."
        };

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }
}

