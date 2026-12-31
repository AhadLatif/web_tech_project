import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  getDocumentSharing,
  removeDocumentPermission,
  updateDocumentVisibility,
  upsertDocumentPermission,
  type SharingSettingsDto,
  type UpdateVisibilityRequest,
  type UpsertPermissionRequest,
} from "./sharingApi";

export const sharingKeys = {
  detail: (documentId: string) => ["sharing", documentId] as const,
};

export interface UpsertPermissionVariables {
  documentId: string;
  payload: UpsertPermissionRequest;
}

export interface RemovePermissionVariables {
  documentId: string;
  userId: string;
}

export interface UpdateVisibilityVariables {
  documentId: string;
  payload: UpdateVisibilityRequest;
}

export function useDocumentSharing(documentId: string, open: boolean) {
  return useQuery({
    queryKey: sharingKeys.detail(documentId),
    queryFn: ({ signal }) => getDocumentSharing(documentId, signal),
    // Defer fetching until the dialog is actually opened so mounting ShareDialog in the
    // editor header or dashboard cards never triggers eager background requests.
    enabled: open && Boolean(documentId),
    retry: false,
  });
}

// All mutations accept documentId in variables rather than closing over hook props so
// cache updates and invalidations always target the document the request was sent for.
export function useUpsertPermission() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ documentId, payload }: UpsertPermissionVariables) =>
      upsertDocumentPermission(documentId, payload),
    onSuccess: (saved, variables) => {
      const key = sharingKeys.detail(variables.documentId);
      queryClient.setQueryData<SharingSettingsDto>(key, (current) => {
        if (!current) return current;
        const exists = current.permissions.some(
          (item) => item.userId === saved.userId,
        );
        const permissions = exists
          ? current.permissions.map((item) =>
              item.userId === saved.userId ? saved : item,
            )
          : [...current.permissions, saved];
        return { ...current, permissions };
      });
      void queryClient.invalidateQueries({ queryKey: key });
    },
  });
}

export function useRemovePermission() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ documentId, userId }: RemovePermissionVariables) =>
      removeDocumentPermission(documentId, userId),
    onSuccess: (_data, variables) => {
      const key = sharingKeys.detail(variables.documentId);
      queryClient.setQueryData<SharingSettingsDto>(key, (current) => {
        if (!current) return current;
        return {
          ...current,
          permissions: current.permissions.filter(
            (item) => item.userId !== variables.userId,
          ),
        };
      });
      void queryClient.invalidateQueries({ queryKey: key });
    },
  });
}

export function useUpdateVisibility() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ documentId, payload }: UpdateVisibilityVariables) =>
      updateDocumentVisibility(documentId, payload),
    onSuccess: (updated, variables) => {
      const key = sharingKeys.detail(variables.documentId);
      queryClient.setQueryData<SharingSettingsDto>(key, (current) => {
        if (!current) return current;
        return {
          ...current,
          visibility: updated.visibility,
          publicRole: updated.publicRole,
        };
      });
      void queryClient.invalidateQueries({ queryKey: key });
    },
  });
}
