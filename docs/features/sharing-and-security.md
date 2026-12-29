# Feature Notes — Sharing, Permissions & Security

**Owners:** Ahad Latif (Member 4) & Muhammad Ahmed (Member 3)

## Overview
This module controls who can view, edit, or share a document, and provides the shared backend foundation for safe configuration and error handling.

- **Planned user flows:** Share dialog, Public/Private link toggles, Viewer/Editor email invites, and live access revocation over SignalR.
- **Key backend files:**
  - `apps/api/Features/Sharing/` — Owner-only REST endpoints, business rules, DTOs, and focused database queries for sharing and collaborator permissions.
  - `apps/api/Common/DocumentAccessService.cs` — Computes a user's effective role (`Owner`, `Editor`, `Viewer`, or `None`) using a fail-closed default.
  - `apps/api/Common/DomainExceptions.cs` & `apps/api/Common/GlobalExceptionHandler.cs` — Shared domain error types and centralized HTTP error translation.
  - `apps/api/Common/PostgresExceptionExtensions.cs` — Repository helper for catching duplicate-key database errors.
  - `apps/api/Common/AppOptions.cs` & `apps/api/Program.cs` — Startup configuration binding and validation.
- **Key frontend files:** `apps/web/src/features/sharing/` *(planned)*

---

## Sharing & Permissions Backend (Viva Guide)

### How Sharing Works End-to-End
1. **Owner-Only Access Control:** Every sharing route requires a signed-in user (anonymous callers receive `401 Unauthorized`). Before any read or change happens, the service verifies that the document exists (`404 Not Found` if missing) and delegates to the access service to confirm the caller is the document owner (`403 Forbidden` for invited editors, viewers, or outsiders).
2. **Visibility Rules (Domain Invariants):** A private document must always have no public role, and a public document must grant either viewer or editor access. The service enforces these rules before touching the database so invalid states return a clean `400 Bad Request` with field-level error details instead of failing deep inside a database constraint.
3. **Inviting & Updating Collaborators (Upsert):** Owners invite collaborators by email with either a viewer or editor role. If the user is already a collaborator, their role is updated in place rather than failing with a duplicate error. Owners cannot add themselves as collaborators, and inviting an unregistered email returns `404 Not Found`.
4. **Revoking Access:** Removing a collaborator deletes their permission row and returns `204 No Content`. Attempting to remove the document owner is rejected (`400 Bad Request`), and removing someone who has no permission returns `404 Not Found`. Live SignalR session eviction will hook directly into these update and removal paths once the collaboration hub is built.

---

## Configuration & Error Handling Architecture (Viva Guide)

### 1. Fail-Fast Configuration at Startup
Instead of discovering a broken setting when a real user triggers an email or login flow, the API validates all required configuration sections when the server boots:
- **Frontend origin, email settings, and database connection string** are checked immediately at startup. If a URL is malformed, a port is out of range, or the connection string is blank, the process refuses to start with a clear error.
- **Google OAuth is optional locally:** leaving both credentials empty disables Google sign-in cleanly for local development, but providing only one of the two fails fast at startup to catch half-configured deployments.
- **Immutability and secret safety:** Configuration values are read-only once bound, and ASP.NET Core automatically layers local settings, `.NET User Secrets`, and host environment variables so secrets stay out of Git and production environment variables always take precedence.

### 2. Decoupled Domain Errors & Centralized HTTP Mapping
Business services express *what* went wrong (invalid input, forbidden action, missing resource, or state conflict) without knowing anything about HTTP status codes.
- **Why this matters here:** The same permission and sharing logic is used by both REST endpoints and our real-time SignalR hub. Keeping HTTP status codes out of services prevents transport logic from leaking into business rules.
- **Single translation boundary:** One global exception handler catches domain errors, logs them as warnings (since they are expected user/business outcomes rather than crashes), and converts them into standard **RFC 7807 Problem Details** responses (`400`, `403`, `404`, `409`), preserving field-level validation errors for forms.
- **Safe handling of unexpected bugs:** Any unhandled exception is logged in full on the server as an error, while production clients only receive a generic `500 Internal Server Error` message so stack traces and SQL queries never leak.

### 3. Translating Database Constraint Errors in Repositories
Controllers should never inspect raw PostgreSQL error codes. When a concurrent write hits a unique constraint in PostgreSQL (SQLSTATE `23505`), the repository catches the database exception using a small helper and rethrows a domain conflict error. The global handler then turns that into a clean `409 Conflict` response.

### 4. Patterns We Deliberately Left Out
To keep the codebase right-sized for a 4-student, 13-day project, we intentionally skipped patterns that fit large Node/Express or multi-tenant SaaS systems better than this app:
- **Custom JSON wrapper envelopes (`{ success, data, error, meta }`):** ASP.NET Core and our API contract already standardize on direct JSON payloads for success and RFC 7807 Problem Details for errors.
- **Masking `403 Forbidden` as `404 Not Found`:** Our document IDs are already unguessable UUIDv7 values, and our security specification explicitly tests distinct `401`, `403`, and `404` responses.
- **Automatic database retry loops for deadlocks:** Unnecessary operational complexity for our expected traffic scale.



