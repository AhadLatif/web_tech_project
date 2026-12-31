import { useRef, useState, type ReactNode } from "react";
import * as Dialog from "@radix-ui/react-dialog";
import * as Tooltip from "@radix-ui/react-tooltip";
import { Share2, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { CollaboratorList } from "./CollaboratorList";
import { GeneralAccessSection } from "./GeneralAccessSection";
import { InviteCollaboratorForm } from "./InviteCollaboratorForm";
import { ShareDialogError } from "./ShareDialogError";
import { ShareDialogFooter } from "./ShareDialogFooter";
import { ShareDialogSkeleton } from "./ShareDialogSkeleton";
import { getApiErrorMessage } from "./sharingApi";
import { useDocumentSharing } from "./useDocumentSharing";
import { useShareDialogActions } from "./useShareDialogActions";

export interface ShareDialogProps {
  documentId: string;
  documentTitle?: string;
  open?: boolean;
  onOpenChange?: (open: boolean) => void;
  trigger?: ReactNode;
}

export function ShareDialog({
  documentId,
  documentTitle,
  open,
  onOpenChange,
  trigger,
}: ShareDialogProps) {
  const isControlled = open !== undefined;
  const [internalOpen, setInternalOpen] = useState(false);
  const [retryingError, setRetryingError] = useState<{
    documentId: string;
    message: string;
  } | null>(null);
  const contentRef = useRef<HTMLDivElement>(null);
  const isOpen = isControlled ? open : internalOpen;

  const sharingQuery = useDocumentSharing(documentId, isOpen);
  const actions = useShareDialogActions(documentId, isOpen);

  function handleOpenChange(nextOpen: boolean) {
    if (!isControlled) setInternalOpen(nextOpen);
    if (!nextOpen) {
      actions.clearVisibilityError();
      setRetryingError(null);
    }
    onOpenChange?.(nextOpen);
  }

  function handleRetryLoad() {
    const message = getApiErrorMessage(
      sharingQuery.error,
      "Check your connection and try again.",
    );
    setRetryingError({ documentId, message });
    void sharingQuery.refetch().finally(() => {
      setRetryingError((current) =>
        current?.documentId === documentId ? null : current,
      );
    });
  }

  const activeRetryError =
    retryingError?.documentId === documentId ? retryingError.message : null;
  const showLoadError =
    !sharingQuery.data &&
    (sharingQuery.isError ||
      (Boolean(activeRetryError) && sharingQuery.isFetching));

  const triggerNode =
    trigger !== undefined ? (
      trigger
    ) : !isControlled ? (
      <Button type="button" size="sm">
        <Share2 size={15} aria-hidden="true" />
        Share
      </Button>
    ) : null;

  const heading = documentTitle?.trim()
    ? `Share “${documentTitle.trim()}”`
    : "Share document";

  return (
    <Tooltip.Provider delayDuration={300}>
      <Dialog.Root open={isOpen} onOpenChange={handleOpenChange}>
        {triggerNode && <Dialog.Trigger asChild>{triggerNode}</Dialog.Trigger>}
        <Dialog.Portal>
          <Dialog.Overlay className="fixed inset-0 z-40 bg-slate-900/40 backdrop-blur-[1px]" />
          <Dialog.Content
            ref={contentRef}
            tabIndex={-1}
            onOpenAutoFocus={(event) => {
              // Focus the dialog container instead of the first button (Close) so
              // the Close icon tooltip does not open automatically over the header.
              event.preventDefault();
              contentRef.current?.focus();
            }}
            className="fixed top-1/2 left-1/2 z-50 w-[calc(100vw-2rem)] max-w-lg -translate-x-1/2 -translate-y-1/2 rounded-lg bg-surface text-ink shadow-xl ring-1 ring-slate-900/10 focus:outline-none"
          >
            <div className="flex items-start justify-between gap-4 border-b border-border px-6 py-4">
              <div className="min-w-0">
                <Dialog.Title className="truncate text-base font-semibold text-ink">
                  {heading}
                </Dialog.Title>
                <Dialog.Description className="mt-0.5 text-xs text-muted">
                  Invite teammates and choose who can open this document.
                </Dialog.Description>
              </div>
              <Tooltip.Root>
                <Tooltip.Trigger asChild>
                  <Dialog.Close asChild>
                    <Button
                      type="button"
                      variant="ghost"
                      size="icon"
                      aria-label="Close share dialog"
                      className="size-8 shrink-0 text-muted hover:text-ink"
                    >
                      <X size={16} aria-hidden="true" />
                    </Button>
                  </Dialog.Close>
                </Tooltip.Trigger>
                <Tooltip.Portal>
                  <Tooltip.Content
                    sideOffset={5}
                    className="z-[70] rounded bg-ink px-2 py-1 text-xs text-white"
                  >
                    Close
                  </Tooltip.Content>
                </Tooltip.Portal>
              </Tooltip.Root>
            </div>

            <div
              key={documentId}
              className="max-h-[70vh] overflow-y-auto px-6 py-5"
            >
              {showLoadError ? (
                <ShareDialogError
                  message={
                    sharingQuery.isError
                      ? getApiErrorMessage(
                          sharingQuery.error,
                          "Check your connection and try again.",
                        )
                      : (activeRetryError ??
                        "Check your connection and try again.")
                  }
                  isRetrying={sharingQuery.isFetching}
                  onRetry={handleRetryLoad}
                />
              ) : sharingQuery.isPending ? (
                <ShareDialogSkeleton />
              ) : sharingQuery.data ? (
                <div className="space-y-6">
                  <InviteCollaboratorForm
                    isPending={actions.isInviting}
                    onInvite={actions.handleInvite}
                  />
                  <div className="border-t border-border pt-5">
                    <CollaboratorList
                      permissions={sharingQuery.data.permissions}
                      pendingUserIds={actions.pendingUserIdsForDoc}
                      onRoleChange={actions.handleRoleChange}
                      onRemove={actions.handleRemoveCollaborator}
                    />
                  </div>
                  <div className="border-t border-border pt-5">
                    <GeneralAccessSection
                      visibility={sharingQuery.data.visibility}
                      publicRole={sharingQuery.data.publicRole}
                      isPending={actions.isVisibilityPending}
                      errorMessage={actions.visibilityError}
                      onVisibilityChange={actions.handleVisibilityChange}
                    />
                  </div>
                </div>
              ) : null}
            </div>

            <ShareDialogFooter
              key={`footer-${documentId}`}
              documentId={documentId}
            />
          </Dialog.Content>
        </Dialog.Portal>
      </Dialog.Root>
    </Tooltip.Provider>
  );
}
