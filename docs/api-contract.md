# API & SignalR Collaboration Contracts

This document is the shared contract between frontend (`apps/web`) and backend (`apps/api`). ASP.NET Core 10 also serves the live OpenAPI spec at `/openapi/v1.json` in development.

All HTTP error responses follow **RFC 7807 `ProblemDetails`**:
```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "detail": "You do not have permission to edit this document."
}
```

Frontend HTTP calls go through one typed client (`apps/web/src/lib/apiClient.ts`) using `credentials: "include"` and the header `X-Requested-With: XMLHttpRequest`.

---

## 1. Authentication Endpoints (Owner: Member 1)

| Method & Route | Auth | Request Body | Success | Errors |
| :--- | :--- | :--- | :--- | :--- |
| `POST /api/auth/register` | Public | `{ "displayName": "Ali", "email": "ali@uni.edu", "password": "..." }` | `201` `{ "message": "Verification email sent." }` | `400` validation, `409` email exists |
| `POST /api/auth/verify-email` | Public | `{ "userId": "uuid", "token": "..." }` | `200` `{ "message": "Email verified." }` | `400` invalid/expired token |
| `POST /api/auth/resend-verification` | Public | `{ "email": "ali@uni.edu" }` | `200` `{ "message": "If an unverified account exists, a link was sent." }` | `429` rate limit |
| `POST /api/auth/login` | Public | `{ "email": "ali@uni.edu", "password": "..." }` | `200` `UserDto` + sets `HttpOnly` cookie | `401` bad credentials, `403` unverified email |
| `POST /api/auth/logout` | Signed-in | — | `204 No Content` (clears cookie) | `401` |
| `GET /api/auth/me` | Public* | — | `200` `UserDto` | `401` if not signed in |
| `GET /api/auth/google/login` | Public | Query `?returnUrl=/dashboard` | `302` Redirect to Google OAuth | — |

`UserDto`:
```json
{
  "id": "01940000-0000-7000-8000-000000000001",
  "email": "ali@uni.edu",
  "displayName": "Ali Khan",
  "avatarUrl": null
}
```

---

## 2. Document Metadata Endpoints (Owner: Member 2)

These endpoints manage metadata and dashboard lists only. Document body content is synchronized exclusively over SignalR (`/hubs/documents`).

| Method & Route | Auth & Permission | Request Body | Success | Errors |
| :--- | :--- | :--- | :--- | :--- |
| `GET /api/documents/owned` | Signed-in | — | `200` `DocumentSummaryDto[]` | `401` |
| `GET /api/documents/shared` | Signed-in | — | `200` `SharedDocumentSummaryDto[]` | `401` |
| `POST /api/documents` | Signed-in | `{ "title": "Project Notes" }` (optional, defaults to `"Untitled Document"`) | `201` `DocumentDetailDto` | `400`, `401` |
| `GET /api/documents/{id}` | Public (if doc Public) or Owner/Invited | — | `200` `DocumentDetailDto` | `401`, `403`, `404` |
| `PATCH /api/documents/{id}` | Owner or Editor (signed-in) | `{ "title": "Updated Title" }` | `200` `DocumentDetailDto` | `400`, `401`, `403`, `404` |
| `DELETE /api/documents/{id}` | **Owner only** | — | `204 No Content` | `401`, `403`, `404` |

`DocumentDetailDto`:
```json
{
  "id": "01940000-0000-7000-8000-000000000042",
  "title": "Sprint Notes",
  "ownerId": "01940000-0000-7000-8000-000000000001",
  "ownerName": "Ali Khan",
  "effectiveRole": "Editor",
  "visibility": "Private",
  "publicRole": "None",
  "createdAt": "2026-12-24T10:00:00Z",
  "updatedAt": "2026-12-24T10:15:00Z"
}
```

---

## 3. Sharing & Permissions Endpoints (Owner: Member 4)

All sharing management endpoints require the caller to be the **document owner**.

| Method & Route | Request Body | Success | Errors |
| :--- | :--- | :--- | :--- |
| `GET /api/documents/{id}/sharing` | — | `200` `{ "visibility": "Private", "publicRole": "None", "permissions": [PermissionDto] }` | `401`, `403`, `404` |
| `PUT /api/documents/{id}/visibility` | `{ "visibility": "Public", "publicRole": "Viewer" }` | `200` `{ "visibility": "Public", "publicRole": "Viewer" }` | `400`, `401`, `403`, `404` |
| `POST /api/documents/{id}/permissions` | `{ "email": "sara@uni.edu", "role": "Editor" }` | `200` `PermissionDto` (creates or updates role) | `400`, `401`, `403`, `404` |
| `DELETE /api/documents/{id}/permissions/{userId}` | — | `204 No Content` (revokes DB row + active SignalR session) | `401`, `403`, `404` |

---

## 4. Real-Time SignalR Contract (`/hubs/documents`) (Owners: Member 3 + Member 2)

### Client → Server Methods
| Method | Arguments | Server Enforcement & Behavior |
| :--- | :--- | :--- |
| `JoinDocument` | `(Guid docId)` | Checks `DocumentAccessService`. Throws `HubException("Forbidden")` if `None`. Adds connection to group `doc:{docId}` and returns `InitialSyncDto { snapshot: byte[]?, updates: byte[][], latestSeq: long, effectiveRole: string, displayName: string }`. |
| `LeaveDocument` | `(Guid docId)` | Removes connection from group `doc:{docId}` and `DocumentConnectionTracker`. |
| `SendUpdate` | `(Guid docId, byte[] update)` | Rejects if `update.Length > 262144` (256 KB) or role is not `Owner`/`Editor`. Appends to `document_updates`, updates `documents.updated_at`, broadcasts `ReceiveUpdate` to `OthersInGroup`. |
| `SendAwareness` | `(Guid docId, byte[] state)` | Rejects if `state.Length > 16384` (16 KB) or role is `None`. Broadcasts `ReceiveAwareness` to `OthersInGroup` (not saved to DB). |
| `SaveSnapshot` | `(Guid docId, byte[] snapshot, long upToSeq)` | Checks `Owner`/`Editor`. Replaces `documents.yjs_snapshot`, sets `snapshot_seq = upToSeq`, deletes `document_updates` where `id <= upToSeq` in one transaction. |

### Server → Client Events
| Event | Payload | Client Handling |
| :--- | :--- | :--- |
| `ReceiveUpdate` | `(byte[] update, long seq)` | Call `Y.applyUpdate(ydoc, new Uint8Array(update), 'remote')`. |
| `ReceiveAwareness` | `(byte[] state)` | Call `applyAwarenessUpdate(awareness, new Uint8Array(state), 'remote')`. |
| `AccessChanged` | `(string newRole)` | If `"None"`: disconnect, show toast, redirect to `/dashboard`. If `"Viewer"`: call `editor.setEditable(false)` and show read-only banner. |

---

## 5. Parallel Work & Contract Change Rules

- **Frontend mocking:** Until a teammate merges their backend endpoints, frontend work can read typed fixtures from `apps/web/src/lib/mocks.ts` when `VITE_USE_MOCKS=true`.
- **Changing a contract:** Any PR that changes a route, DTO field, status code, or SignalR method must update this file in the same PR and request review from the teammate who consumes that contract.

