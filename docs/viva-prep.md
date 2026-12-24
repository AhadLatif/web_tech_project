# Viva Preparation Guide (Jan 7–10, 2027)

Because our final project score is the **average of all four individual viva scores**, every member must be able to explain the entire application—not just the feature they coded.

## 1. Team Walkthrough Schedule

- **Walkthrough #1 (Dec 30, 30 min):** After Integration #1. Each member takes 7 minutes to walk through their controller, service, repository, React component, and one test.
- **Walkthrough #2 (Jan 4, 30 min):** After deployment. Walk through the live deployed app, security matrix, and SignalR + Yjs simultaneous editing flow.
- **Dry-Run Viva (Jan 7–8, 60 min):** Teammates quiz each other on the 12 core topics below without reading notes.

---

## 2. Core Topics Every Member Must Explain

1. **Modular Monolith & Patterns:** Why one ASP.NET Core project with 4 feature folders instead of microservices; how `Controller → Service → Focused Repository → AppDbContext` separates HTTP handling, business logic, and SQL queries.
2. **ASP.NET Core Request Lifecycle & DI:** Middleware order (`ExceptionHandler` → `HttpsRedirection` → `StaticFiles` → `Routing` → `Cors` → `Authentication` → `Authorization` → `Controllers` / `SignalR Hub`). Difference between `Scoped` (`AppDbContext`, Services, Repositories) and `Singleton` (`DocumentConnectionTracker`).
3. **HTTP & REST Conventions:** Difference between `POST`, `GET`, `PATCH`, `PUT`, and `DELETE`; why we return `201`, `204`, `400`, `401`, `403`, `404` and RFC 7807 `ProblemDetails`.
4. **React State & Hooks:** Why `@tanstack/react-query` manages server data (caching, loading, error states) while `Y.Doc` + Tiptap owns editor state (never copying document text into `useState` on every keystroke).
5. **Entity Framework Core 10 & PostgreSQL 18:** How `IdentityDbContext` maps C# entities to PostgreSQL tables, why we use `Guid.CreateVersion7()` for IDs, how `ON DELETE CASCADE` cleans up permissions/updates when a document is deleted, and why migrations beat `EnsureCreated()`.
6. **Authentication vs. Authorization:** Authentication proves *who you are* (ASP.NET Core Identity `HttpOnly` cookie via password or Google SSO). Authorization decides *what you can do* (`DocumentAccessService` resolving `Owner → Explicit Permission → Public Role → None`).
7. **Google SSO & Email Verification:** How OAuth 2.0 authorization code exchange happens server-to-server on `/signin-google`, why Google-authenticated accounts are marked `EmailConfirmed = true`, and how Mailpit tests real email verification locally.
8. **Cookie Security:** Why `HttpOnly`, `SameSite=Lax` cookies beat storing JWTs in `localStorage` (protects against XSS token theft and avoids putting JWTs in WebSocket query strings).
9. **WebSockets & SignalR:** Why REST polling is too slow for live editing; what SignalR gives us (persistent WebSockets, named groups `doc:{id}`, automatic reconnect, cookie auth) and what it does *not* give us (conflict resolution).
10. **Simultaneous Editing & CRDTs (Yjs):** Why whole-document overwrites lose concurrent edits; how Yjs assigns logical IDs `(clientId, clock)` so updates merge identically in any order; how `origin === 'remote'` stops infinite echo loops; how `yjs_snapshot` + `document_updates` + 100-update compaction keeps PostgreSQL fast.
11. **Security Controls:** How we prevent IDOR (UUIDs + server-side `DocumentAccessService`), XSS (ProseMirror schema, zero `dangerouslySetInnerHTML`), SQL injection (parameterized EF Core LINQ), and unauthorized live edits (server checks role on `SendUpdate` + pushes `AccessChanged` on revocation).
12. **Git & CI Workflow:** Trunk-based short-lived feature branches, PR reviews, squash-merging, and what our GitHub Actions checks catch automatically.

---

## 3. Live Viva Demo Script (5 Minutes)

Practice running this exact sequence cleanly:
1. **Auth:** Register a new account → open Mailpit (or inbox) → click verification link → sign in. Also show Google SSO login.
2. **Dashboard:** Create a new document → show it in **Owned by me** → rename it.
3. **Formatting:** Type text, change font family & font size, apply bold/italic, add bullet and numbered lists → refresh the page to prove PostgreSQL Yjs persistence.
4. **Sharing & Simultaneous Editing:** Open **Share**, invite User B as **Editor** (or enable Public Editor link). Open User B in an Incognito window → type in both windows at the exact same time → show live cursors and zero lost characters.
5. **Security & Revocation:** Change User B from **Editor** to **Viewer** (or remove access) → show User B immediately switch to read-only (or get disconnected) without even refreshing the page.

