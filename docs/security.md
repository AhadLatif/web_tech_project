# Authentication & Application Security

This document defines how authentication, authorization, and web security work in our application, plus the security test cases we verify before submission.

## 1. Session Strategy: `HttpOnly` Cookie vs. JWT in `localStorage`

- **Option A — JWT stored in `localStorage`:**
  - *How it works:* Backend issues a signed JWT on login; React saves it in `localStorage` and attaches it in `Authorization` headers and SignalR query strings.
  - *Why I rejected it:* Any XSS bug can read `localStorage` and steal the token. Browsers cannot attach custom headers to WebSocket handshakes, forcing SignalR to put JWTs in URL query strings where they leak into proxy and server logs.
- **Option B — ASP.NET Core Identity `HttpOnly` Cookies (Chosen):**
  - *How it works:* ASP.NET Core Identity issues an encrypted `HttpOnly`, `Secure` (over HTTPS), `SameSite=Lax` cookie. In local dev, Vite proxies `/api` and `/hubs` to the ASP.NET backend so both share the same origin.
  - *Why I picked it:* JavaScript cannot read `HttpOnly` cookies, and both `fetch()` and SignalR WebSockets send the cookie automatically without exposing tokens in URLs.

---

## 2. Access-Control Matrix (Google Docs Model)

`DocumentAccessService` computes a caller's effective role on every HTTP request and SignalR call using this strict precedence order:
**`Owner` → `Explicit Permission (Editor / Viewer)` → `Public Role (if Visibility == Public)` → `None`**.

| Actor | View Doc | Edit Content | Rename Title | Manage Sharing | Delete Doc |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **Owner** | Yes | Yes | Yes | Yes | Yes |
| **Invited Editor** | Yes | Yes | Yes | No | No |
| **Invited Viewer** | Yes | No | No | No | No |
| **Signed-in User + Public Link (Viewer)** | Yes | No | No | No | No |
| **Signed-in User + Public Link (Editor)** | Yes | Yes | Yes | No | No |
| **Anonymous Visitor + Public Link (Viewer)** | Yes | No | No | No | No |
| **Anonymous Visitor + Public Link (Editor)** | Yes | Yes (as Guest) | No | No | No |
| **Anonymous Visitor + Private Doc** | No (`401`) | No (`401`) | No (`401`) | No (`401`) | No (`401`) |
| **Revoked User (Private Doc)** | No (`403`) | No (`403`) | No (`403`) | No (`403`) | No (`403`) |

---

## 3. Prioritized Security Controls

1. **Server-Side Authorization Everywhere:** Hiding a button in React is only UX, never security. Every controller action and SignalR Hub method calls `DocumentAccessService`.
2. **IDOR Prevention:** Document IDs use unpredictable UUIDv7s (`Guid.CreateVersion7()`), and every read/write checks ownership or permission rows before returning data.
3. **XSS Prevention:** Tiptap/ProseMirror parses and renders content strictly through its typed node schema. We never use `dangerouslySetInnerHTML` anywhere in `apps/web`.
4. **SQL Injection Prevention:** All database queries use EF Core parameterized LINQ. No string-concatenated raw SQL.
5. **CSRF Protection:** `SameSite=Lax` cookies + strict CORS allow-list (exact frontend origin, never `*` with credentials) + required `X-Requested-With: XMLHttpRequest` header on state-changing `/api/*` requests.
6. **CORS & WebSocket Origin Validation:** ASP.NET Core CORS policy explicitly allows only our configured frontend origin(s) for both `/api/*` and `/hubs/documents`.
7. **Payload Size & Input Limits:** Reject SignalR `SendUpdate` payloads `> 256 KB` and `SendAwareness` payloads `> 16 KB`. Validate `title` length (`1..200` chars) and email formats via DataAnnotations.
8. **Live Access Revocation:** Deleting a user's permission or changing a public document to Private/Viewer immediately pushes `AccessChanged` through `DocumentHub` and removes revoked connections from the SignalR group.
9. **Public Repository Secret Hygiene:** Because our GitHub repository must be public, `.env`, `appsettings.Local.json`, and any credentials are `.gitignore`d. Google OAuth `ClientId`/`ClientSecret` and SMTP keys live strictly in `.NET User Secrets` locally and host environment variables in deployment.
10. **No Dev-Auth Bypass in Production:** Our dev-only database seeder runs strictly inside `if (app.Environment.IsDevelopment())` and creates normal Identity accounts with real passwords—never a backdoor header that skips authentication.

---

## 4. Required Security & Permission Test Cases

Every item below is verified by automated xUnit integration tests in `tests/Api.Tests`:
- Unauthenticated `GET /api/documents/owned` returns `401`.
- Unauthenticated `GET /api/documents/{privateId}` returns `401`.
- Signed-in non-member `GET /api/documents/{privateId}` returns `403`.
- Invited `Viewer` calling `PATCH /api/documents/{id}` or `DELETE /api/documents/{id}` returns `403`.
- Invited `Viewer` calling SignalR `SendUpdate` throws `HubException` and writes zero rows to `document_updates`.
- Invited `Editor` calling `DELETE /api/documents/{id}` or `PUT /api/documents/{id}/visibility` returns `403`.
- Public `Viewer` link allows anonymous `GET /api/documents/{id}` and `JoinDocument`, but rejects `SendUpdate`.
- Revoking a user's permission immediately blocks subsequent `GET` and `SendUpdate` calls.

