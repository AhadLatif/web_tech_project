import { useRef, useState } from "react";
import { toast } from "sonner";
import {
  getApiErrorMessage,
  type CollaboratorRole,
  type PermissionDto,
  type UpdateVisibilityRequest,
  type UpsertPermissionRequest,
} from "./sharingApi";
import {
  useRemovePermission,
  useUpdateVisibility,
  useUpsertPermission,
} from "./useDocumentSharing";

export function useShareDialogActions(documentId: string, isOpen: boolean) {
  const [pendingUserKeys, setPendingUserKeys] = useState<string[]>([]);
  const [pendingVisibilityDocs, setPendingVisibilityDocs] = useState<string[]>(
    [],
  );
  const [visibilityErrorState, setVisibilityErrorState] = useState<{
    documentId: string;
    message: string;
  } | null>(null);

  // Ref-backed synchronous guards prevent overlapping requests from rapid clicks
  // before React flushes the disabled state for a row or visibility toggle.
  const inFlightUsersRef = useRef<Set<string>>(new Set());
  const inFlightVisibilityRef = useRef<Set<string>>(new Set());

  // Separate invite and per-row role mutations so changing a collaborator's
  // role never flips the Invite submit button into an "Inviting…" state.
  const inviteMutation = useUpsertPermission();
  const roleMutation = useUpsertPermission();
  const removeMutation = useRemovePermission();
  const visibilityMutation = useUpdateVisibility();

  if (
    visibilityErrorState &&
    (!isOpen || visibilityErrorState.documentId !== documentId)
  ) {
    setVisibilityErrorState(null);
  }

  const visibilityError =
    isOpen && visibilityErrorState?.documentId === documentId
      ? visibilityErrorState.message
      : undefined;

  const isVisibilityPending = pendingVisibilityDocs.includes(documentId);

  const pendingUserIdsForDoc = new Set(
    pendingUserKeys
      .filter((key) => key.startsWith(`${documentId}:`))
      .map((key) => key.slice(documentId.length + 1)),
  );

  function clearVisibilityError() {
    setVisibilityErrorState(null);
  }

  function handleInvite(payload: UpsertPermissionRequest) {
    return inviteMutation.mutateAsync({ documentId, payload });
  }

  async function handleRoleChange(
    person: PermissionDto,
    nextRole: CollaboratorRole,
  ) {
    const key = `${documentId}:${person.userId}`;
    if (inFlightUsersRef.current.has(key)) return;

    inFlightUsersRef.current.add(key);
    setPendingUserKeys((prev) => (prev.includes(key) ? prev : [...prev, key]));
    try {
      const saved = await roleMutation.mutateAsync({
        documentId,
        payload: { email: person.email, role: nextRole },
      });
      toast.success(`Updated ${saved.displayName} to ${saved.role}.`);
    } catch (error) {
      toast.error(
        getApiErrorMessage(error, "Could not update collaborator role."),
      );
    } finally {
      inFlightUsersRef.current.delete(key);
      setPendingUserKeys((prev) => prev.filter((item) => item !== key));
    }
  }

  async function handleRemoveCollaborator(
    person: PermissionDto,
  ): Promise<boolean> {
    const key = `${documentId}:${person.userId}`;
    if (inFlightUsersRef.current.has(key)) return false;

    inFlightUsersRef.current.add(key);
    setPendingUserKeys((prev) => (prev.includes(key) ? prev : [...prev, key]));
    try {
      await removeMutation.mutateAsync({ documentId, userId: person.userId });
      toast.success(`Removed ${person.displayName} from this document.`);
      return true;
    } catch (error) {
      toast.error(getApiErrorMessage(error, "Could not remove collaborator."));
      return false;
    } finally {
      inFlightUsersRef.current.delete(key);
      setPendingUserKeys((prev) => prev.filter((item) => item !== key));
    }
  }

  async function handleVisibilityChange(payload: UpdateVisibilityRequest) {
    if (inFlightVisibilityRef.current.has(documentId)) return;

    const targetDocId = documentId;
    inFlightVisibilityRef.current.add(targetDocId);
    setPendingVisibilityDocs((prev) =>
      prev.includes(targetDocId) ? prev : [...prev, targetDocId],
    );
    setVisibilityErrorState(null);
    try {
      const updated = await visibilityMutation.mutateAsync({
        documentId: targetDocId,
        payload,
      });
      toast.success(
        updated.visibility === "Private"
          ? "Access restricted to invited people."
          : `Anyone with the link can now ${updated.publicRole === "Editor" ? "edit" : "view"}.`,
      );
    } catch (error) {
      const message = getApiErrorMessage(
        error,
        "Could not update link access settings.",
      );
      setVisibilityErrorState({ documentId: targetDocId, message });
      toast.error(message);
    } finally {
      inFlightVisibilityRef.current.delete(targetDocId);
      setPendingVisibilityDocs((prev) =>
        prev.filter((id) => id !== targetDocId),
      );
    }
  }

  return {
    isInviting: inviteMutation.isPending,
    isVisibilityPending,
    pendingUserIdsForDoc,
    visibilityError,
    clearVisibilityError,
    handleInvite,
    handleRoleChange,
    handleRemoveCollaborator,
    handleVisibilityChange,
  };
}
