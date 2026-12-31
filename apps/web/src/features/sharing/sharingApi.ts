import { ApiError, apiRequest } from "@/lib/apiClient";

export type CollaboratorRole = "Viewer" | "Editor";
export type DocumentVisibility = "Private" | "Public";
export type PublicRole = "None" | CollaboratorRole;

export interface PermissionDto {
  userId: string;
  email: string;
  displayName: string;
  avatarUrl: string | null;
  role: CollaboratorRole;
  createdAt: string;
}

export interface SharingSettingsDto {
  visibility: DocumentVisibility;
  publicRole: PublicRole;
  permissions: PermissionDto[];
}

export interface VisibilityResponseDto {
  visibility: DocumentVisibility;
  publicRole: PublicRole;
}

// Discriminated union mirrors PostgreSQL constraint CK_documents_public_role:
// Private documents always use PublicRole = "None"; Public documents grant Viewer or Editor.
export type UpdateVisibilityRequest =
  | { visibility: "Private"; publicRole: "None" }
  | { visibility: "Public"; publicRole: CollaboratorRole };

export interface UpsertPermissionRequest {
  email: string;
  role: CollaboratorRole;
}

function sharingBasePath(documentId: string): string {
  return `/api/documents/${encodeURIComponent(documentId)}`;
}

export function getDocumentSharing(
  documentId: string,
  signal?: AbortSignal,
): Promise<SharingSettingsDto> {
  return apiRequest<SharingSettingsDto>(
    `${sharingBasePath(documentId)}/sharing`,
    { signal },
  );
}

export function updateDocumentVisibility(
  documentId: string,
  request: UpdateVisibilityRequest,
): Promise<VisibilityResponseDto> {
  // Enforce the visibility/publicRole invariant at the request boundary as well as the type level.
  const payload: UpdateVisibilityRequest =
    request.visibility === "Private"
      ? { visibility: "Private", publicRole: "None" }
      : { visibility: "Public", publicRole: request.publicRole };

  return apiRequest<VisibilityResponseDto>(
    `${sharingBasePath(documentId)}/visibility`,
    {
      method: "PUT",
      body: JSON.stringify(payload),
    },
  );
}

export function upsertDocumentPermission(
  documentId: string,
  request: UpsertPermissionRequest,
): Promise<PermissionDto> {
  return apiRequest<PermissionDto>(
    `${sharingBasePath(documentId)}/permissions`,
    {
      method: "POST",
      body: JSON.stringify({
        email: request.email.trim(),
        role: request.role,
      }),
    },
  );
}

export function removeDocumentPermission(
  documentId: string,
  userId: string,
): Promise<void> {
  return apiRequest<void>(
    `${sharingBasePath(documentId)}/permissions/${encodeURIComponent(userId)}`,
    { method: "DELETE" },
  );
}

// ASP.NET Core ValidationProblemDetails may key field errors in either camelCase ("email")
// or PascalCase ("Email") depending on whether DataAnnotations or DomainValidationException threw.
export function extractFieldError(
  error: unknown,
  fieldName: string,
): string | undefined {
  if (!(error instanceof ApiError) || !error.problem?.errors) {
    return undefined;
  }

  const target = fieldName.toLowerCase();
  for (const [key, messages] of Object.entries(error.problem.errors)) {
    if (key.toLowerCase() === target && messages.length > 0 && messages[0]) {
      return messages[0];
    }
  }
  return undefined;
}

export function getApiErrorMessage(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    const errors = error.problem?.errors;
    if (errors) {
      for (const messages of Object.values(errors)) {
        if (messages.length > 0 && messages[0]) {
          return messages[0];
        }
      }
    }
    if (error.problem?.detail) {
      return error.problem.detail;
    }
    if (error.status === 401) {
      return "Your session expired. Sign in again to manage sharing.";
    }
    return error.problem?.title || error.message || fallback;
  }

  if (error instanceof Error && error.message) {
    return error.message;
  }

  return fallback;
}
