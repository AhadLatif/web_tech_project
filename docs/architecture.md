# System Architecture & Data Flows

This document explains how the frontend, backend, database, and real-time collaboration fit together. Every diagram and step-by-step flow is written so all four team members can explain the entire system during individual vivas.

## 1. High-Level Architecture (Modular Monolith)

I chose a **Modular Monolith** over microservices. Microservices add network hops, distributed auth, and multiple deployments that slow down a four-person student team on a 13-day deadline. Instead, we run one ASP.NET Core 10 backend split into four clean feature modules: **Auth**, **Documents**, **Sharing**, and **Collaboration**.

```mermaid
flowchart LR
    subgraph Browser["Browser (React 19 + Vite 8 SPA)"]
        UI["Pages & shadcn/ui"]
        Editor["Tiptap v3 + Y.Doc (CRDT)"]
        HTTP["Typed Fetch Client (REST)"]
        SRClient["SignalR + Custom Yjs Provider"]
        UI --> HTTP
        Editor --> SRClient
    end

    subgraph API["ASP.NET Core 10 Modular Monolith"]
        AuthMod["Auth Module\n(Identity + Google OAuth)"]
        DocMod["Documents Module\n(CRUD + Dashboard)"]
        ShareMod["Sharing Module\n(ACL + Public Links)"]
        CollabMod["Collaboration Module\n(DocumentHub + Yjs Store)"]
        AccessSvc["DocumentAccessService\n(Central Permission Check)"]
        DocMod --> AccessSvc
        ShareMod --> AccessSvc
        CollabMod --> AccessSvc
    end

    subgraph Infra["Infrastructure (Docker locally / Managed in Demo)"]
        PG[("PostgreSQL 18\n(Users, Docs, Permissions,\nYjs Snapshots & Updates)")]
        Mail["Mailpit (Local) /\nResend SMTP (Demo)"]
    end

    HTTP -- "HTTPS /api/* + Auth Cookie" --> API
    SRClient -- "WSS /hubs/documents + Auth Cookie" --> CollabMod
    API -- "EF Core 10" --> PG
    AuthMod -- "Verification Emails" --> Mail
```

---

## 2. Backend & Frontend Patterns (Pragmatic, No Over-Engineering)

We use standard architectural patterns where they genuinely improve clarity and testability, and skip heavy enterprise abstractions (no MediatR, no CQRS, no `IGenericRepository<T>`, no AutoMapper).

### Backend (`apps/api`)
- **MVC Web API Flow:** `Controller` → `Feature Service` → `Focused Repository` (only where queries deserve isolation, e.g., `IDocumentRepository`, `IPermissionRepository`, `ICollaborationRepository`) → `AppDbContext`.
  - Controllers stay thin: accept DTOs, call one service method, return HTTP status codes (`200`, `201`, `204`, `400`, `401`, `403`, `404`).
  - Services hold business rules and authorization checks.
  - Focused Repositories keep EF Core queries clean and easy to read (4–6 methods each, never a 40-method generic wrapper).
- **Dependency Injection (DI):** Constructor injection registered in `Program.cs`:
  - `Scoped`: `AppDbContext`, Repositories, Feature Services, `DocumentAccessService`.
  - `Singleton`: `DocumentConnectionTracker` (tracks live SignalR connections per document).
- **Options Pattern (`IOptions<T>`):** Strongly typed config classes (`GoogleAuthOptions`, `EmailOptions`, `FrontendOptions`) bound from `appsettings.json` / User Secrets / environment variables.
- **Validation & Error Handling:** DataAnnotations on request DTOs plus one global `IExceptionHandler` returning standard **RFC 7807 `ProblemDetails`** JSON without leaking stack traces in production.
- **Logging:** Built-in ASP.NET Core `ILogger<T>` with structured fields (`UserId`, `DocumentId`, `ConnectionId`).

### Frontend (`apps/web`)
- **Routing:** `react-router-dom` (`/login`, `/register`, `/verify-email`, `/dashboard`, `/docs/:id`).
- **Server State:** `@tanstack/react-query` for user session, owned/shared document lists, and sharing settings.
- **Editor State:** Owned strictly by `Y.Doc` + Tiptap v3 inside the editor page. Never copy rich-text HTML into React `useState` on every keystroke.
- **Local UI State:** Plain React `useState` for dialogs, dropdowns, and toolbar toggles.

---

## 3. Core Data Flows (Step-by-Step)

### 3.1 Authentication: Email/Password + Verification & Google SSO

```mermaid
sequenceDiagram
    participant B as Browser (React)
    participant API as ASP.NET Core Identity
    participant G as Google OAuth
    participant DB as PostgreSQL 18
    participant M as Mailpit / Email

    Note over B,M: Path 1 — Email + Password Registration
    B->>API: POST /api/auth/register {displayName, email, password}
    API->>DB: Create user (EmailConfirmed = false, salted PBKDF2 hash)
    API->>M: Send verification link /verify-email?userId=...&token=...
    API-->>B: 201 Created ("Check your email to verify")
    B->>API: POST /api/auth/verify-email {userId, token}
    API->>DB: Validate token, set EmailConfirmed = true
    API-->>B: 200 OK (User can now sign in)

    Note over B,G: Path 2 — Google SSO
    B->>API: GET /api/auth/google/login (browser redirect)
    API-->>B: 302 Redirect to Google Consent Screen
    B->>G: User approves Google sign-in
    G-->>API: Callback /signin-google with authorization code
    API->>G: Exchange code for verified Google profile (server-to-server)
    API->>DB: Find or create user (EmailConfirmed = true) + link Google login
    API-->>B: Set HttpOnly Secure SameSite=Lax Auth Cookie + 302 to /dashboard
```

Both login paths issue the exact same ASP.NET Core Identity **cookie**. React never stores raw tokens in `localStorage`, and both `fetch()` and SignalR automatically send the cookie.

### 3.2 Document Create, Fetch, Edit & Save

1. **Create:** Signed-in user clicks "New Document" → `POST /api/documents` → backend creates a `documents` row (`owner_id = currentUser`, `visibility = Private`, `public_role = None`) → returns `{ id, title }`. Browser navigates to `/docs/:id`.
2. **Fetch Metadata:** `/docs/:id` calls `GET /api/documents/{id}`. Backend runs `DocumentAccessService.GetEffectiveRoleAsync(userId, docId)` → resolves `Owner`, `Editor`, `Viewer`, or `None` (`403`/`404`).
3. **Open & Hydrate:** Editor creates a `Y.Doc` and connects to SignalR Hub `/hubs/documents`. It calls `JoinDocument(docId)`. Backend re-checks permissions, adds the connection to group `doc:{id}`, and sends back the saved `yjs_snapshot` plus any newer `document_updates` rows.
4. **Edit & Save:** Typing emits tiny binary `Uint8Array` Yjs updates. The custom provider sends `SendUpdate(docId, bytes)` to SignalR. Backend verifies `Owner` or `Editor` permission, appends the update to PostgreSQL, updates `documents.updated_at`, and broadcasts `ReceiveUpdate` to all other connections in `doc:{id}`.
5. **Reopen:** Opening the document later replays `yjs_snapshot` + remaining `document_updates` into a fresh `Y.Doc`, restoring the exact text and formatting.

### 3.3 Document Sharing (Google Docs Model)

```mermaid
sequenceDiagram
    participant Owner as Owner Browser
    participant API as SharingController
    participant DB as PostgreSQL 18
    participant Hub as DocumentHub (SignalR)
    participant Target as Active Collaborator

    Owner->>API: PUT /api/documents/{id}/visibility {visibility: "Public", publicRole: "Viewer"}
    API->>DB: Verify Owner -> Update documents row
    API-->>Owner: 200 OK {shareUrl, visibility, publicRole}

    Note over Owner,Target: Revoking or downgrading a live collaborator
    Owner->>API: DELETE /api/documents/{id}/permissions/{targetUserId}
    API->>DB: Verify Owner -> Delete permission row
    API->>Hub: NotifyAccessChanged(docId, targetUserId, newRole="None")
    Hub->>Target: Send "AccessChanged(None)" & remove from group doc:{id}
    Target-->>Target: Show toast "Access removed" & redirect to /dashboard
```

---

## 4. Simultaneous Editing Protocol (SignalR + Yjs)

### What SignalR Provides vs. What It Does Not
- **SignalR provides:** WebSocket transport with fallback, document rooms (`Groups`), connection lifecycle events, automatic client reconnect, and ASP.NET Core cookie auth.
- **SignalR does not provide:** Conflict resolution, concurrent text merging, or cursor tracking.

### Why Whole-Document Overwrites Fail
If Alice and Bob both edit the same document and send full HTML on every save, whichever request arrives second overwrites the first. One user's typing disappears silently.

### How Yjs (CRDT) Resolves Conflicts
Yjs assigns every character and formatting mark a unique logical ID `(clientId, clock)`. Each edit produces a tiny binary delta. Applying deltas in *any* order via `Y.applyUpdate()` mathematically converges every connected browser to the identical document.

```mermaid
sequenceDiagram
    participant A as User A (Tiptap + Y.Doc)
    participant Hub as ASP.NET DocumentHub
    participant DB as PostgreSQL 18
    participant B as User B (Tiptap + Y.Doc)

    A->>Hub: JoinDocument(docId)
    Hub->>DB: Check role + load snapshot & updates
    Hub-->>A: InitialSync(snapshot, updates[], role)

    B->>Hub: JoinDocument(docId)
    Hub->>DB: Check role + load snapshot & updates
    Hub-->>B: InitialSync(snapshot, updates[], role)

    Note over A,B: Simultaneous typing
    A->>Hub: SendUpdate(docId, deltaA)
    B->>Hub: SendUpdate(docId, deltaB)
    Hub->>DB: Verify Editor role -> Append deltaA & deltaB
    Hub-->>B: ReceiveUpdate(deltaA)
    Hub-->>A: ReceiveUpdate(deltaB)
    Note over A,B: Both Y.Docs merge deltaA + deltaB -> Identical document
```

### Edge-Case Rules
1. **Preventing Infinite Echo Loops:** Remote updates are applied with `Y.applyUpdate(ydoc, bytes, 'remote')`. The local `ydoc.on('update', (update, origin) => ...)` listener ignores events where `origin === 'remote'`. On the server, SignalR uses `Clients.OthersInGroup("doc:{id}")`.
2. **Duplicate Updates:** Yjs updates are idempotent—applying the same binary update twice has zero effect.
3. **Reconnection & Missed Updates:** On `connection.onreconnected()`, the provider calls `JoinDocument(docId)` again to pull missed updates, applies them to `Y.Doc`, and pushes its local state if the user edited offline and still holds Editor permission.
4. **Live Cursors (`y-protocols/awareness`):** Sent through `SendAwareness(docId, bytes)` as broadcast-only messages (never written to PostgreSQL). Anonymous guests on Public-Edit docs receive a generated session label (e.g., `"Guest A1B2"`).
5. **Server-Side Permission Enforcement:** `JoinDocument` checks read/edit rights; `SendUpdate` re-checks `Owner`/`Editor` rights on the server every time (a read-only viewer cannot bypass UI locks via DevTools). Single updates larger than `256 KB` are rejected.
6. **Live Revocation:** A singleton `DocumentConnectionTracker` tracks active `(connectionId, userId, isAnonymous)` per document. When permissions change or a public link is tightened, the Sharing service pushes `AccessChanged(newRole)` through `IHubContext<DocumentHub>` and removes revoked connections from the SignalR group.
7. **Snapshot Compaction:** Once a document accumulates `>= 100` rows in `document_updates`, a connected editor sends a compacted `Y.encodeStateAsUpdate(ydoc)` via `SaveSnapshot(docId, fullState, lastUpdateSeq)`. In one SQL transaction, the backend updates `documents.yjs_snapshot`, sets `snapshot_seq = lastUpdateSeq`, and deletes updates with `id <= lastUpdateSeq`.

---

## 5. Plan Change Log

- **2026-12-24 — Added Focused Repositories & Standard .NET Patterns:**
  - *Original Plan:* Controllers → Feature Services → `AppDbContext` directly with no repository interfaces.
  - *Problem Found:* Our course teaches MVC separation, Dependency Injection, and Repository patterns; having no repositories made the architecture harder to align with class concepts during vivas.
  - *Updated Plan:* Added focused per-feature repositories (`IDocumentRepository`, `IPermissionRepository`, `ICollaborationRepository`) where queries benefit from isolation, plus constructor DI and `IOptions<T>`, while still avoiding bloated generic repositories.

