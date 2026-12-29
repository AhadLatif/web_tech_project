namespace Api.Common;

// Base class for expected business-rule failures.
// Intentionally carries no HTTP status code so services stay reusable across both
// REST controllers and SignalR hubs (which translate errors into HubException instead of HTTP codes).
public abstract class DomainException(string message, Exception? innerException = null)
    : Exception(message, innerException);

// Raised when input or state violates a business rule (e.g., setting a Private document's public role to Editor).
// Optionally carries field-level error messages so the HTTP handler can return ValidationProblemDetails.
public sealed class DomainValidationException : DomainException
{
    public IReadOnlyDictionary<string, string[]>? Errors { get; }

    public DomainValidationException(
        string message,
        IReadOnlyDictionary<string, string[]>? errors = null)
        : base(message)
    {
        Errors = errors;
    }
}

// Raised when a caller is authenticated (or recognized) but lacks permission for the requested action.
public sealed class ForbiddenException(string message = "You do not have permission to perform this action.")
    : DomainException(message);

// Raised when a target entity (such as a document or user) does not exist.
public sealed class NotFoundException(string message = "The requested resource was not found.")
    : DomainException(message);

// Raised when an operation conflicts with existing persisted state (such as a duplicate unique key).
public sealed class ConflictException(string message, Exception? innerException = null)
    : DomainException(message, innerException);

