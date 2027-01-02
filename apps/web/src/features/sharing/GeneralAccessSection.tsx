import { useId } from "react";
import { Globe, Lock } from "lucide-react";
import { RoleSelect, type SelectOption } from "./RoleSelect";
import type {
  CollaboratorRole,
  DocumentVisibility,
  PublicRole,
  UpdateVisibilityRequest,
} from "./sharingApi";

const VISIBILITY_OPTIONS: readonly SelectOption<DocumentVisibility>[] = [
  { value: "Private", label: "Restricted" },
  { value: "Public", label: "Anyone with the link" },
];

const PUBLIC_ROLE_OPTIONS: readonly SelectOption<CollaboratorRole>[] = [
  { value: "Viewer", label: "Viewer" },
  { value: "Editor", label: "Editor" },
];

function getAccessDescription(
  visibility: DocumentVisibility,
  publicRole: PublicRole,
): string {
  if (visibility === "Private") {
    return "Only you and people you invite can open this document.";
  }
  if (publicRole === "Editor") {
    return "Anyone on the internet with the link can edit this document without signing in.";
  }
  return "Anyone on the internet with the link can view this document without signing in.";
}

interface GeneralAccessSectionProps {
  visibility: DocumentVisibility;
  publicRole: PublicRole;
  isPending: boolean;
  errorMessage?: string;
  onVisibilityChange: (request: UpdateVisibilityRequest) => void;
}

export function GeneralAccessSection({
  visibility,
  publicRole,
  isPending,
  errorMessage,
  onVisibilityChange,
}: GeneralAccessSectionProps) {
  const headingId = useId();
  const visibilityId = useId();
  const publicRoleId = useId();
  const errorId = useId();
  const isPublic = visibility === "Public";
  const effectivePublicRole: CollaboratorRole =
    publicRole === "Editor" ? "Editor" : "Viewer";

  function handleVisibilityChange(next: DocumentVisibility) {
    if (next === visibility) return;

    // Default to least-privilege Viewer when opening a document to public links,
    // and always pair Private with PublicRole = "None" per backend/DB invariants.
    if (next === "Private") {
      onVisibilityChange({ visibility: "Private", publicRole: "None" });
    } else {
      onVisibilityChange({ visibility: "Public", publicRole: "Viewer" });
    }
  }

  function handlePublicRoleChange(nextRole: CollaboratorRole) {
    if (!isPublic || nextRole === publicRole) return;
    onVisibilityChange({ visibility: "Public", publicRole: nextRole });
  }

  return (
    <section aria-labelledby={headingId} className="space-y-3">
      <div className="flex items-center justify-between gap-2">
        <h3 id={headingId} className="text-sm font-medium text-ink">
          General access
        </h3>
        {isPending && (
          <span role="status" className="text-xs text-muted">
            Saving…
          </span>
        )}
      </div>

      <div className="flex items-start gap-3">
        <span
          aria-hidden="true"
          className={
            isPublic
              ? "mt-0.5 grid size-9 shrink-0 place-items-center rounded-full border border-indigo-100 bg-indigo-50 text-primary"
              : "mt-0.5 grid size-9 shrink-0 place-items-center rounded-full border border-border bg-canvas text-muted"
          }
        >
          {isPublic ? <Globe size={16} /> : <Lock size={16} />}
        </span>

        <div className="min-w-0 flex-1 space-y-1.5">
          <div className="flex flex-wrap items-center gap-2">
            <RoleSelect
              id={visibilityId}
              name="visibility"
              ariaLabel="General access level"
              ariaInvalid={Boolean(errorMessage)}
              ariaDescribedBy={errorMessage ? errorId : undefined}
              value={visibility}
              options={VISIBILITY_OPTIONS}
              disabled={isPending}
              size="sm"
              className="w-48"
              onValueChange={handleVisibilityChange}
            />

            {isPublic && (
              <RoleSelect
                id={publicRoleId}
                name="publicRole"
                ariaLabel="Public link role"
                ariaInvalid={Boolean(errorMessage)}
                ariaDescribedBy={errorMessage ? errorId : undefined}
                value={effectivePublicRole}
                options={PUBLIC_ROLE_OPTIONS}
                disabled={isPending}
                size="sm"
                className="w-24"
                onValueChange={handlePublicRoleChange}
              />
            )}
          </div>

          <p className="text-xs leading-relaxed text-muted">
            {getAccessDescription(visibility, publicRole)}
          </p>
        </div>
      </div>

      {errorMessage && (
        <p id={errorId} role="alert" className="text-xs text-danger">
          {errorMessage}
        </p>
      )}
    </section>
  );
}
