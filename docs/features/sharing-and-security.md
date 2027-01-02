# Feature Notes — Sharing, Permissions & Security

**Owners:** Ahad Latif (Member 4) & Muhammad Ahmed (Member 3)

## Overview
This module controls who can view, edit, or share a document, and provides the shared backend foundation for safe configuration and error handling.

- **Planned user flows:** Share dialog, Public/Private link toggles, Viewer/Editor email invites, and live access revocation over SignalR.
- **Key backend files:**
  - `apps/api/Features/Sharing/` — Owner-only REST endpoints, business rules, DTOs, and focused database queries for sharing and collaborator permissions.
  - `apps/api/Features/Collaboration/` — Real-time SignalR hub (`/hubs/documents`), thread-safe live connection tracker, atomic Yjs update/snapshot storage, and live access revocation notifier.
  - `apps/api/Common/DocumentAccessService.cs` — Computes a user's effective role (`Owner`, `Editor`, `Viewer`, or `None`) using a fail-closed default.
  - `apps/api/Common/DomainExceptions.cs` & `apps/api/Common/GlobalExceptionHandler.cs` — Shared domain error types and centralized HTTP error translation.
  - `apps/api/Common/PostgresExceptionExtensions.cs` — Repository helper for catching duplicate-key database errors.
  - `apps/api/Common/AppOptions.cs` & `apps/api/Program.cs` — Startup configuration binding, DI wiring, SignalR frame limit, and hub mapping.
- **Key test files:**
  - `tests/Api.Tests/Sharing/` — Sharing service/endpoint tests and all 9 rows of the Google Docs access-control matrix against PostgreSQL.
  - `tests/Api.Tests/Collaboration/` — Snapshot compaction, connection tracking, real-time hub security, and live revocation integration tests.
  - `apps/web/src/features/sharing/*.test.tsx` — Share Dialog UI and owner-only editor button tests (Vitest + React Testing Library).
- **Key frontend files:** `apps/web/src/features/sharing/` (Share Dialog, invite form, collaborator list, general access controls, query hooks, and API client) + owner-only button mount in `apps/web/src/features/editor/DocumentEditor.tsx`.

---

## Sharing & Permissions Backend (Viva Guide)

### How Sharing Works End-to-End
1. **Owner-Only Access Control:** Every sharing route requires a signed-in user (anonymous callers receive `401 Unauthorized`). Before any read or change happens, the service verifies that the document exists (`404 Not Found` if missing) and delegates to the access service to confirm the caller is the document owner (`403 Forbidden` for invited editors, viewers, or outsiders).
2. **Visibility Rules (Domain Invariants):** A private document must always have no public role, and a public document must grant either viewer or editor access. The service enforces these rules before touching the database so invalid states return a clean `400 Bad Request` with field-level error details instead of failing deep inside a database constraint.
3. **Inviting & Updating Collaborators (Upsert):** Owners invite collaborators by email with either a viewer or editor role. If the user is already a collaborator, their role is updated in place rather than failing with a duplicate error. Owners cannot add themselves as collaborators, and inviting an unregistered email returns `404 Not Found`.
4. **Revoking Access:** Removing a collaborator deletes their permission row, returns `204 No Content`, and immediately pushes the role change to any open real-time editing sessions. Attempting to remove the document owner is rejected (`400 Bad Request`), and removing someone who has no permission returns `404 Not Found`.

---

## Real-Time Collaboration Hub & Live Revocation (Viva Guide)

### How the Real-Time Hub Enforces Security
1. **Fail-Closed Entry & WebSocket Origin Protection:** The real-time hub at `/hubs/documents` intentionally allows unauthenticated WebSocket connections so anonymous visitors can open public links. Because browsers do not enforce CORS on raw WebSocket upgrades, the API validates the `Origin` header on `/hubs` WebSocket handshakes against the configured frontend origin and rejects mismatches with `403 Forbidden`. Inside the hub, every action queries the central access service on the server so unauthorized callers attempting to join a private or nonexistent document are rejected immediately.
2. **Re-Checking Permissions on Every Write & Safe Post-Commit Broadcasts:** Hiding editing controls in the browser is only user experience, never security. Every incoming document edit and snapshot compaction re-verifies that the caller currently holds owner or editor rights on the server. A read-only viewer—or someone whose access was just revoked—trying to send edits through browser developer tools is rejected and writes zero rows to PostgreSQL. Once an edit is committed to PostgreSQL, the hub broadcasts it using a bounded server-owned timeout instead of the sender's connection token so a tab closing right after typing cannot cancel delivery to other collaborators.
3. **Two-Layer Payload Protection (Defense in Depth):** Because SignalR's JSON protocol encodes binary data as Base64 text (which adds a 33% size overhead), the outer SignalR transport allows frames up to 2 MB so valid updates and compacted snapshots are never dropped abruptly mid-socket. Inside the hub, strict binary limits are checked before touching the database: 16 KB for live cursor awareness, 256 KB for incremental edits, and 1 MB for compacted snapshots.
4. **Ephemeral Cursors & Presence:** Live cursor movements and online presence are broadcast directly to other people in the same document room and are never written to PostgreSQL. Anonymous guests on public links are assigned the `"Guest"` display name, which the editor turns into a per-tab label.

### How Live Access Revocation Works Across HTTP and SignalR
- **Why We Track Active Connections in Memory:** SignalR groups are write-only—the server can broadcast to a document's room or evict a known connection, but cannot ask SignalR who is currently inside that room. A thread-safe singleton connection tracker keeps an up-to-date roster of every open tab per document (including anonymous visitors) and cleans entries automatically on leave or disconnect.
- **Clean Boundary Between Sharing and Collaboration:** When an owner changes visibility, downgrades a role, or removes a collaborator over HTTP, the sharing service notifies a focused collaboration notifier instead of handling SignalR plumbing directly.
- **Recomputing Instead of Guessing:** Rather than blindly kicking everyone out, the notifier recomputes each affected user's effective role through the central access service. Removing an explicit editor invite on a public-viewer document downgrades their open tab to read-only viewer instead of disconnecting them, and switching a public document back to private evicts guests and uninvited visitors while leaving explicitly invited editors untouched.
- **Coordinated Join & Evict-Before-Notify:** Joining a document and revoking live access share a lightweight per-document async lock. On join, the server re-verifies permissions, subscribes the connection to the document room, and records it in the tracker *before* loading initial document state—closing both the window where a revoked user could slip in unseen and the gap where live edits committed during hydration could be missed. On revocation, the server finishes removing *every* revoked connection from the SignalR room before sending any revocation notices, runs with a bounded server-owned timeout (so the owner closing their tab cannot abort eviction), and isolates per-connection send failures so one dead socket never stalls evicting remaining tabs.

### Atomic Snapshot Compaction & Concurrency Edge Cases Solved
- **Single-Transaction Compaction:** When an editor sends a compacted Yjs snapshot covering updates up to a sequence number, the repository updates the stored snapshot, advances the document's compacted sequence marker, and deletes older incremental rows inside one PostgreSQL transaction.
- **Protecting Against Concurrent & Out-of-Range Snapshots:** The transaction locks the document row first (in the exact same order as incremental appends) to prevent deadlocks and sequence gaps. If two editors compact at the same time and a slower, older snapshot arrives second, it is safely skipped so the document never rolls backwards and loses edits. If a buggy or malicious client claims a sequence number higher than any persisted edit, the request is rejected so future edits can never be hidden on reload.
- **Client Compaction Contract (Coordination Note for Editor Client):** Because concurrent edits can be broadcast slightly out of sequence order after committing, client-side compaction should only pass a sequence marker up to the highest *contiguous* sequence the client has actually applied (not merely the highest sequence seen), ensuring no in-flight edit is pruned before being merged into the snapshot.

---

## Share Dialog UI (Viva Guide)

### How the Frontend Sharing Flow Works
1. **Owner-Only Entry & Reconnect Stability:** Inside the editor header, the Share button appears only for the document owner on live documents (hidden for editors, viewers, and local demos). If the real-time connection briefly drops and reconnects, the editor remembers ownership so an open Share dialog never closes mid-edit unless the server confirms access actually changed.
2. **Lazy Data Loading & Resilient States:** Sharing settings are fetched only when the dialog opens. While loading, section-shaped skeleton placeholders appear instead of a bare spinner. If the initial load fails, the dialog displays a clear error message (with friendly wording for expired sessions) and a Retry button; if a background refresh fails after data is already loaded, the existing controls remain usable instead of wiping the screen.
3. **Inviting & Managing Collaborators:** The invite form validates email format before sending requests and surfaces server-side RFC 7807 validation errors inline (such as unknown email addresses or trying to invite the owner). Each invited collaborator row lets the owner switch between viewer and editor roles or remove access with per-row pending locks so rapid clicks cannot trigger overlapping requests.
4. **General Access & Copy Link:** Owners can switch between private restricted access and public link access (`Viewer` by default when enabling a public link, following least privilege). Changing visibility or removing a collaborator calls the backend sharing endpoints, which immediately broadcast live role changes or evictions to open editing tabs over SignalR. The footer's Copy Link button copies the canonical `/docs/:id` URL and confirms with a toast notification.
5. **Security & Accessibility Safeguards:** Collaborator avatar images only load strict `https://` URLs with `no-referrer` (blocking unsafe URL schemes and relative API paths) and fall back cleanly to initials if an image fails. The dialog and role menus use Radix UI primitives for keyboard navigation, focus trapping, and portaled dropdowns, focus the dialog container on open (avoiding stray close-button tooltips), and return focus cleanly after removing a row.
6. **Reusability Across Screens:** The Share dialog works both with its built-in Share button inside the editor and in controlled mode so the Dashboard can open it directly from document card menus without duplicating code.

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



