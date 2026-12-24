# Team Ownership & Dependency Matrix

We use **vertical feature ownership**: every member builds frontend, backend, tests, and documentation for their assigned feature so everyone understands full-stack development for the viva.

## 1. Team Roster & Collaboration Structure

| Slot | Team Member | Default Feature Assignment | Notes |
| :--- | :--- | :--- | :--- |
| **Member 1** | **Rafia Mehmood** | Identity & User Management (Auth, Email Verification, Google SSO) | May swap feature assignment with Ehtisham Adeel before starting implementation. |
| **Member 2** | **Ehtisham Adeel** | Document Management (CRUD, Owned & Shared Dashboard) | May swap feature assignment with Rafia Mehmood before starting implementation. |
| **Member 3** | **Muhammad Ahmed** | Rich-Text Editor & Real-Time Collaboration Client (Tiptap v3 + Yjs + SignalR) | Works collaboratively with Ahad Latif across collaboration transport, live permissions, and revocation. |
| **Member 4** | **Ahad Latif** | Sharing, Permissions, Security & Backend Collaboration Integration (`DocumentAccessService`, `DocumentHub` security/revocation) | Works collaboratively with Muhammad Ahmed across collaboration, sharing, and security. |

> **Swap Rule (Members 1 & 2):** Rafia Mehmood and Ehtisham Adeel may swap **Identity & User Management** and **Document Management** before branching off `main`. If they swap, update this table in a quick PR so branch prefixes and issue owners stay accurate.

---

## 2. Feature Allocations

### Member 1 — Rafia Mehmood *(swappable with Member 2)*
**Feature: Identity & User Management**
- **Deliverables:** Email + password registration with email verification (Mailpit locally / SMTP in demo), login/logout, session restoration (`/api/auth/me`), Google SSO (`/api/auth/google/login`), user profile menu, and auth integration tests.
- **Owned Paths:** `apps/api/Features/Auth/`, `apps/web/src/features/auth/`, `tests/Api.Tests/Auth/`
- **Feature Doc & AI Log:** `docs/features/auth.md`, `docs/ai-decision-logs/rafia-mehmood.md`
- **Branch Prefix:** `feat/m1-*`
- **Dependencies:** None after Day 1 foundation.
- **Acceptance Criteria:** Unverified users cannot log in; clicking the verification link enables login; Google SSO creates/links the user and sets the `HttpOnly` cookie; logout clears session.
- **Estimated Effort:** 4–5 days.

### Member 2 — Ehtisham Adeel *(swappable with Member 1)*
**Feature: Document Management**
- **Deliverables:** Create, rename, and delete documents; Owned-by-me and Shared-with-me dashboard lists; `/api/documents/*` endpoints, `DocumentService`, `IDocumentRepository`, and document CRUD tests.
- **Owned Paths:** `apps/api/Features/Documents/`, `apps/web/src/features/documents/`, `tests/Api.Tests/Documents/`
- **Feature Doc & AI Log:** `docs/features/documents.md`, `docs/ai-decision-logs/ehtisham-adeel.md`
- **Branch Prefix:** `feat/m2-*`
- **Dependencies:** Calls `DocumentAccessService` (stubbed in Foundation, finalized by Ahad Latif).
- **Acceptance Criteria:** Owned/shared lists load accurately with loading, error, and empty states; non-owners cannot delete a document; creating a document routes straight to `/docs/:id`.
- **Estimated Effort:** 4–5 days.

### Member 3 & Member 4 — Muhammad Ahmed & Ahad Latif *(Collaborative Pair)*
Because real-time collaboration, live cursors, sharing permissions, and live access revocation are tightly coupled and carry the highest technical risk, **Muhammad Ahmed** and **Ahad Latif** work collaboratively across these two modules:

#### Muhammad Ahmed (Member 3 — Primary: Editor & Live Sync)
- **Deliverables:** Tiptap v3 editor (`undoRedo: false`), formatting toolbar (font family, font size, bold/italic/underline/strike, headings, bullet & numbered lists, alignment), custom SignalR + Yjs client provider, live cursors (`CollaborationCaret`), reconnect sync, and read-only viewer UI mode.
- **Primary Paths:** `apps/web/src/features/editor/`, `apps/api/Features/Collaboration/` (paired with Ahad Latif)
- **Feature Doc & AI Log:** `docs/features/editor-and-collaboration.md`, `docs/ai-decision-logs/muhammad-ahmed.md`
- **Branch Prefix:** `feat/m3-*`
- **Acceptance Criteria:** Two independent browsers type simultaneously without losing characters; formatting persists across reloads; read-only viewers see live updates without being able to edit.

#### Ahad Latif (Member 4 — Primary: Sharing, Authorization & Collaboration Transport/Security)
- **Deliverables:** Share dialog UI (invite by email, change/remove role, Private/Public + Viewer/Editor toggle, copy link), `/api/documents/{id}/sharing` & `permissions` endpoints, `DocumentAccessService`, co-building `DocumentHub` + `ICollaborationRepository` (Yjs persistence, 100-update snapshot compaction, live revocation via `IHubContext<DocumentHub>`), and security/permission integration tests.
- **Primary Paths:** `apps/api/Features/Sharing/`, `apps/api/Common/DocumentAccessService.cs`, `apps/web/src/features/sharing/`, `apps/api/Features/Collaboration/` (paired with Muhammad Ahmed), `tests/Api.Tests/Sharing/`
- **Feature Doc & AI Log:** `docs/features/sharing-and-security.md`, `docs/ai-decision-logs/ahad-latif.md`
- **Branch Prefix:** `feat/m4-*`
- **Acceptance Criteria:** All 9 rows of the access-control matrix in `docs/security.md` pass automated tests; revoking or downgrading a live editor immediately takes effect on their active SignalR connection.

---

## 3. Feature Documentation Rule (Viva Readiness)

Each member maintains a short, plain-English doc in `docs/features/` for their module covering:
1. **What it does** (user flow in 3–5 bullet points).
2. **Key files** (exact paths for Controller, Service, Repository, and React components).
3. **How it talks to other modules** (e.g., how Documents calls `DocumentAccessService`, or how Sharing triggers `DocumentHub`).
4. **Tricky bugs or edge cases solved** (so teammates can answer viva questions about it).

---

## 4. Shared-File Hotspots (Coordinate Before Editing)

Announce in team chat before opening a PR that modifies any of these files:
- `apps/api/Program.cs`
- `apps/api/Data/AppDbContext.cs` and `apps/api/Data/Migrations/`
- `apps/web/src/App.tsx`
- `apps/web/package.json`, `apps/web/package-lock.json`, and `apps/api/Api.csproj`
- `apps/web/src/components/ui/*`

---

## 5. Cross-Review & Walkthroughs

- **PR Review Pairs:**
  - Rafia Mehmood ↔ Ehtisham Adeel (Auth + Documents)
  - Muhammad Ahmed ↔ Ahad Latif (Editor/Collaboration + Sharing/Security)
- **Mandatory Walkthroughs:** Two 30-minute team walkthroughs (**Dec 30** and **Jan 4**) where each member uses their `docs/features/*.md` note to explain their code to the other three teammates.
