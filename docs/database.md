# Database Design & EF Core Migration Strategy

This document defines our PostgreSQL 18 schema, content storage strategy, constraints, indexes, and how four developers share EF Core 10 migrations without Git conflicts.

## 1. Document Content Storage (Single Source of Truth)

Maintaining two representations of a document (for example, both HTML and Yjs binary state) causes drift bugs whenever one updates without the other. We store **only one source of truth** for content:

- **Option A — Plain HTML or Tiptap JSON (`jsonb`):**
  - *How it works:* Serialize the editor to HTML or ProseMirror JSON and overwrite a single column on save.
  - *Why I rejected it:* Drops Yjs CRDT metadata (client IDs and logical clocks), breaking offline merge and concurrent editing recovery on reconnect or reopen.
- **Option B — Yjs Binary Snapshot + Incremental Updates (`bytea`) (Chosen):**
  - *How it works:* `documents.yjs_snapshot` stores the latest compacted binary Yjs state, while `document_updates` appends small live binary deltas (`bytea`). At 100 incremental rows, a client compacts and replaces `yjs_snapshot` while pruning old rows.
  - *Why I picked it:* Single source of truth for all text and rich-text formatting (fonts, sizes, bold, lists). Dashboard queries only read SQL metadata (`title`, `updated_at`, `owner_id`) and never decode binary content.

---

## 2. Entity-Relationship Diagram

```mermaid
erDiagram
    ASP_NET_USERS ||--o{ ASP_NET_USER_LOGINS : "has external logins (Google)"
    ASP_NET_USERS ||--o{ DOCUMENTS : "owns"
    ASP_NET_USERS ||--o{ DOCUMENT_PERMISSIONS : "is granted access"
    DOCUMENTS ||--o{ DOCUMENT_PERMISSIONS : "has explicit permissions"
    DOCUMENTS ||--o{ DOCUMENT_UPDATES : "accumulates Yjs deltas"

    ASP_NET_USERS {
        uuid id PK
        varchar email UK
        bool email_confirmed
        text password_hash
        varchar display_name
        varchar avatar_url
        timestamptz created_at
    }

    ASP_NET_USER_LOGINS {
        varchar login_provider PK
        varchar provider_key PK
        uuid user_id FK
    }

    DOCUMENTS {
        uuid id PK
        varchar title
        uuid owner_id FK
        smallint visibility "0=Private, 1=Public"
        smallint public_role "0=None, 1=Viewer, 2=Editor"
        bytea yjs_snapshot "nullable compacted Yjs state"
        bigint snapshot_seq "last compacted update id"
        timestamptz created_at
        timestamptz updated_at
    }

    DOCUMENT_PERMISSIONS {
        uuid id PK
        uuid document_id FK
        uuid user_id FK
        smallint role "1=Viewer, 2=Editor"
        uuid granted_by_id FK
        timestamptz created_at
    }

    DOCUMENT_UPDATES {
        bigint id PK "Identity sequence"
        uuid document_id FK
        uuid actor_user_id FK "nullable for anonymous public edit"
        bytea update_data "max 256 KB"
        timestamptz created_at
    }
```

### Why There Is No Separate `share_links` Table
Following Google Docs, each document has one canonical link (`/docs/{id}`) controlled by `visibility` (`Private` or `Public`) and `public_role` (`None`, `Viewer`, `Editor`). Keeping those two columns on `documents` avoids a redundant 1:1 join table.

---

## 3. Table Specifications

### 3.1 `asp_net_users` (`ApplicationUser : IdentityUser<Guid>`)
Managed by ASP.NET Core Identity (alongside `asp_net_user_logins` for Google SSO and standard Identity token tables).

| Column | PostgreSQL Type | Constraints | Notes |
| :--- | :--- | :--- | :--- |
| `id` | `uuid` | PK | Generated via `Guid.CreateVersion7()` (.NET 10 time-ordered UUID for index locality) |
| `email` | `varchar(256)` | NOT NULL, UNIQUE (`normalized_email`) | Case-insensitive uniqueness managed by Identity |
| `email_confirmed` | `boolean` | NOT NULL, default `false` | `true` after email verification link or Google SSO |
| `password_hash` | `text` | NULLABLE | Null for Google-only users |
| `display_name` | `varchar(100)` | NOT NULL | Shown in dashboard, sharing dialog, and live cursors |
| `avatar_url` | `varchar(500)` | NULLABLE | Optional Google profile picture |
| `created_at` | `timestamptz` | NOT NULL | UTC |

### 3.2 `documents`
| Column | PostgreSQL Type | Constraints | Notes |
| :--- | :--- | :--- | :--- |
| `id` | `uuid` | PK | Unpredictable UUID in `/docs/{id}` prevents sequential ID guessing |
| `title` | `varchar(200)` | NOT NULL, default `'Untitled Document'` | Editable document title |
| `owner_id` | `uuid` | NOT NULL, FK → `asp_net_users(id)` | `ON DELETE CASCADE` |
| `visibility` | `smallint` | NOT NULL, default `0` | `0 = Private`, `1 = Public` |
| `public_role` | `smallint` | NOT NULL, default `0` | `0 = None`, `1 = Viewer`, `2 = Editor` |
| `yjs_snapshot` | `bytea` | NULLABLE | Compacted binary Yjs state (`null` for brand-new empty doc) |
| `snapshot_seq` | `bigint` | NOT NULL, default `0` | Highest `document_updates.id` folded into `yjs_snapshot` |
| `created_at` | `timestamptz` | NOT NULL | UTC |
| `updated_at` | `timestamptz` | NOT NULL | Updated on rename or content edit |

- **Index:** `IX_documents_owner_id_updated_at` on `(owner_id, updated_at DESC)` for fast "Owned by me" listing.
- **Check Constraint:** `CK_documents_public_role`: `(visibility = 0 AND public_role = 0) OR (visibility = 1 AND public_role IN (1, 2))`.

### 3.3 `document_permissions`
| Column | PostgreSQL Type | Constraints | Notes |
| :--- | :--- | :--- | :--- |
| `id` | `uuid` | PK | |
| `document_id` | `uuid` | NOT NULL, FK → `documents(id)` | `ON DELETE CASCADE` |
| `user_id` | `uuid` | NOT NULL, FK → `asp_net_users(id)` | `ON DELETE CASCADE` |
| `role` | `smallint` | NOT NULL | `1 = Viewer`, `2 = Editor` (`CHECK (role IN (1, 2))`) |
| `granted_by_id` | `uuid` | NULLABLE, FK → `asp_net_users(id)` | `ON DELETE SET NULL` |
| `created_at` | `timestamptz` | NOT NULL | UTC |

- **Unique Constraint:** `UQ_document_permissions_doc_user` on `(document_id, user_id)`.
- **Index:** `IX_document_permissions_user_id` on `(user_id)` for fast "Shared with me" listing.
- **Ownership Rule:** Owners are never inserted into `document_permissions`; `documents.owner_id` always takes precedence.

### 3.4 `document_updates`
| Column | PostgreSQL Type | Constraints | Notes |
| :--- | :--- | :--- | :--- |
| `id` | `bigint` | PK, `GENERATED ALWAYS AS IDENTITY` | Strictly ordered sequence for replay and compaction |
| `document_id` | `uuid` | NOT NULL, FK → `documents(id)` | `ON DELETE CASCADE` |
| `actor_user_id` | `uuid` | NULLABLE, FK → `asp_net_users(id)` | `ON DELETE SET NULL`; null for anonymous public editors |
| `update_data` | `bytea` | NOT NULL | Raw Yjs binary delta (max `256 KB` enforced in Hub) |
| `created_at` | `timestamptz` | NOT NULL | UTC |

- **Index:** `IX_document_updates_doc_id_seq` on `(document_id, id ASC)` for ordered replay since `snapshot_seq`.

---

## 4. EF Core 10 Migration Strategy

1. **Upfront Initial Migration (`001_InitialSchema`):** We generate the complete schema for all four modules once during foundation setup so all four developers branch off `main` without waiting on each other's tables or colliding in `AppDbContextModelSnapshot.cs`.
2. **Subsequent Schema Changes:** Only one PR may add a migration at a time. The author announces it in team chat, pulls latest `main`, runs `dotnet ef migrations add <DescriptiveName>`, and merges before another migration is generated.
3. **Applying Migrations:** Developers run `dotnet ef database update` locally (never `EnsureCreated()`).

---

## 5. Local Database & Email Setup

Each developer runs isolated local infrastructure via root `compose.yaml`:
- **`postgres:18`** on `localhost:5432` with a named Docker volume (`pgdata`).
- **`axllent/mailpit:latest`** on SMTP `localhost:1025` and Web UI `http://localhost:8025` for inspecting real email verification links locally.
- Local non-secret defaults live in `.env.example` and `appsettings.Development.json`; real secrets (Google OAuth `ClientId`/`ClientSecret`, production DB connection string) live in `.NET User Secrets` locally and hosting environment variables in deployment.

