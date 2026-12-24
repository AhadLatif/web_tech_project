---
trigger: model_decision
description: Backend engineering rules, security invariants, ASP.NET Core 10 MVC/Service/Repository layering, SignalR/Yjs guards, and EF Core 10 migration hygiene in apps/api.
---

# Backend Engineering Contract & Security Invariants

> **Normative.** Read this before writing or modifying any backend controller, service, repository, SignalR Hub, or EF Core entity in `apps/api/`. Follow `docs/architecture.md`, `docs/database.md`, `docs/api-contract.md`, and `docs/security.md` as the source of truth.

---

## 1. Fail-Closed Security Defaults (Never Fail Open)

- **Default Deny:** `IDocumentAccessService.GetEffectiveRoleAsync()` always defaults to `EffectiveRole.None`. If a document does not exist or permissions are ambiguous, deny access (`401`/`403`/`404` on HTTP; `HubException` on SignalR).
- **Server-Side Enforcement Everywhere:** Never rely on hidden frontend buttons as security. Every document, sharing, and collaboration action must verify permissions on the server.
- **No Auth Bypass Shortcuts:** Never add pass-through middleware, magic debug headers, or fake auth handlers that skip ASP.NET Core Identity. Dev seeding runs strictly inside `if (app.Environment.IsDevelopment())` and creates normal Identity accounts with real passwords.
- **Role Precedence (Google Docs Model):**
  `Owner` → `Explicit Permission (Editor / Viewer)` → `Public Role (when Visibility == Public)` → `None`.

---

## 2. Clean MVC / Service / Focused Repository Layering

Keep the backend flat and understandable—no MediatR, no CQRS boilerplate, no `IGenericRepository<T>`.

- **Controllers (`apps/api/Features/<Feature>/*Controller.cs`):**
  - Thin HTTP adapters only: validate request DTOs, call one service method, and return explicit status codes (`200`, `201`, `204`, `400`, `401`, `403`, `404`) with RFC 7807 `ProblemDetails` on errors.
  - Never inject `AppDbContext` directly into a controller.
  - Never return EF Core entity classes (`ApplicationUser`, `Document`, `DocumentPermission`) directly; always map to C# `record` DTOs.
- **Services (`apps/api/Features/<Feature>/*Service.cs`):**
  - Own business logic, authorization checks via `IDocumentAccessService`, and domain invariants.
  - Enforce domain invariants at the service boundary:
    - Owners are never inserted into `document_permissions`.
    - `Private` documents must always have `PublicRole == None`.
    - Only the `Owner` may delete a document or manage sharing settings.
    - Non-owners (including `Editor`) can never escalate their own role or remove another user.
- **Focused Repositories (`IDocumentRepository`, `IPermissionRepository`, `ICollaborationRepository`):**
  - Pure EF Core 10 data access scoped to one feature's tables (4–6 clear methods each).
  - Always pass `CancellationToken ct = default` on async methods.
  - Use parameterized EF Core LINQ queries only—never string-interpolated raw SQL.
- **Dependency Injection & Options:**
  - Register `AppDbContext`, repositories, feature services, and `IDocumentAccessService` as `Scoped`.
  - Register `DocumentConnectionTracker` as `Singleton`.
  - Read config via strongly typed `IOptions<T>` (`FrontendOptions`, `EmailOptions`, `GoogleAuthOptions`), never scattered `IConfiguration[...]` lookups inside services.

---

## 3. SignalR & Yjs Real-Time Invariants (`apps/api/Features/Collaboration/`)

- **Re-Check Permissions on Every Write:** `JoinDocument` checks read/edit access, and `SendUpdate` / `SaveSnapshot` must re-verify `Owner` or `Editor` permission on the server every time (a `Viewer` calling `SendUpdate` via DevTools must fail with `HubException` and write zero rows).
- **Enforce Payload Limits:** Reject `SendUpdate` payloads larger than `256 KB` and `SendAwareness` payloads larger than `16 KB`.
- **Never Persist Awareness:** Cursor/presence updates (`SendAwareness`) are broadcast-only (`Clients.OthersInGroup`) and must never be written to PostgreSQL.
- **Live Revocation:** When `SharingService` removes a collaborator or tightens public visibility, notify active connections via `IHubContext<DocumentHub>` (`AccessChanged`) and remove revoked connections from the document's SignalR group.
- **Single Source of Truth for Content:** Never add a second `html` or `json` content column to `documents`; all content lives in `documents.yjs_snapshot` + `document_updates`.

---

## 4. EF Core 10 & PostgreSQL 18 Migration Rules

- **Never Edit Merged Migrations:** Committed migrations on `main` must never be edited, renamed, or deleted.
- **One Migration PR at a Time:** Announce in team chat before running `dotnet ef migrations add <Name>` so two branches do not collide in `AppDbContextModelSnapshot.cs`.
- **Always Use Migrations:** Never call `Database.EnsureCreated()` in app code or tests; apply schema changes via `dotnet ef database update` or `Database.MigrateAsync()`.
- **No Hardcoded Secrets or Ports:** Read `ConnectionStrings:DefaultConnection` from `appsettings.Development.json` / environment variables and OAuth/SMTP secrets from `.NET User Secrets` locally or host env vars in deployment.

---

## 5. Mandatory Verification Before Reporting Done

Run and report the exact output of:
```bash
dotnet format apps/api/Api.csproj --verify-no-changes
dotnet build WebTechProject.slnx
dotnet test WebTechProject.slnx
```
