# Document Management

**Owner:** Ehtisham Adeel (Member 2)

## What it does

- Creates new documents with a default title.
- Displays Owned by me and Shared with me lists.
- Allows owners and editors to rename documents.
- Allows only owners to delete documents.
- Opens documents at `/docs/:id`.

## Key files

### Backend
- `apps/api/Features/Documents/DocumentsController.cs` — HTTP endpoints
- `apps/api/Features/Documents/DocumentService.cs` — business rules
- `apps/api/Features/Documents/DocumentRepository.cs` — database queries
- `apps/api/Features/Documents/DocumentDtos.cs` — request and response data

### Frontend
- `apps/web/src/features/documents/documentsApi.ts` — API requests
- `apps/web/src/features/documents/DocumentsDashboard.tsx` — dashboard
- `apps/web/src/features/documents/DocumentCard.tsx` — document cards
- `apps/web/src/features/documents/DocumentActionDialog.tsx` — rename and delete dialogs

## How it connects

The controller calls DocumentService.
The service uses IDocumentAccessService to check permissions.
The repository uses Entity Framework Core to access PostgreSQL.

React Query manages dashboard requests and refreshes lists after changes.

## Edge cases

- Empty titles are rejected.
- Titles cannot exceed 200 characters.
- Non-owners cannot delete documents.
- Viewers cannot rename documents.
- Empty lists display a message.
- Failed requests display an error.

## Verification

- Backend build passed.
- Six Documents unit tests passed.
- Frontend typecheck, lint, tests and build passed.
- Authenticated end-to-end testing is pending.
