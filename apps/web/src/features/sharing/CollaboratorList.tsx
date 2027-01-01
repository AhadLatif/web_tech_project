import { useId, useRef, useState } from "react";
import * as Tooltip from "@radix-ui/react-tooltip";
import { Trash2, Users } from "lucide-react";
import { Button } from "@/components/ui/button";
import { RoleSelect, type SelectOption } from "./RoleSelect";
import type { CollaboratorRole, PermissionDto } from "./sharingApi";

const ROLE_OPTIONS: readonly SelectOption<CollaboratorRole>[] = [
  { value: "Viewer", label: "Viewer" },
  { value: "Editor", label: "Editor" },
];

function getSafeAvatarUrl(raw: string | null): string | null {
  if (!raw) return null;
  try {
    // Parse with no base URL so relative paths ("/api/...") fail alongside non-HTTPS schemes.
    const parsed = new URL(raw);
    return parsed.protocol === "https:" ? parsed.href : null;
  } catch {
    return null;
  }
}

function getInitials(displayName: string, email: string): string {
  const parts = displayName.trim().split(/\s+/).filter(Boolean);
  if (parts.length > 0) {
    return parts
      .slice(0, 2)
      .map((part) => Array.from(part)[0] ?? "")
      .join("")
      .toUpperCase();
  }
  return (Array.from(email.trim())[0] ?? "?").toUpperCase();
}

function CollaboratorAvatar({ person }: { person: PermissionDto }) {
  const safeUrl = getSafeAvatarUrl(person.avatarUrl);
  const [failedUrl, setFailedUrl] = useState<string | null>(null);
  const showImage = Boolean(safeUrl) && failedUrl !== safeUrl;

  if (showImage && safeUrl) {
    return (
      <img
        src={safeUrl}
        alt=""
        referrerPolicy="no-referrer"
        onError={() => setFailedUrl(safeUrl)}
        className="size-8 shrink-0 rounded-full border border-border object-cover"
      />
    );
  }

  return (
    <span
      aria-hidden="true"
      className="grid size-8 shrink-0 place-items-center rounded-full border border-indigo-100 bg-indigo-50 text-xs font-semibold text-primary"
    >
      {getInitials(person.displayName, person.email)}
    </span>
  );
}

interface CollaboratorListProps {
  permissions: PermissionDto[];
  pendingUserIds: ReadonlySet<string>;
  onRoleChange: (person: PermissionDto, nextRole: CollaboratorRole) => void;
  onRemove: (person: PermissionDto) => Promise<boolean>;
}

export function CollaboratorList({
  permissions,
  pendingUserIds,
  onRoleChange,
  onRemove,
}: CollaboratorListProps) {
  const headingId = useId();
  const headingRef = useRef<HTMLHeadingElement>(null);

  async function handleRemoveClick(person: PermissionDto) {
    const removed = await onRemove(person);
    if (removed) {
      // Recover focus to the section heading after the clicked row unmounts.
      headingRef.current?.focus();
    }
  }

  return (
    <section aria-labelledby={headingId} className="space-y-3">
      <div className="flex items-baseline justify-between gap-2">
        <h3
          id={headingId}
          ref={headingRef}
          tabIndex={-1}
          className="text-sm font-medium text-ink focus:outline-none"
        >
          People with access
        </h3>
        {permissions.length > 0 && (
          <span className="text-xs tabular-nums text-muted">
            {permissions.length}{" "}
            {permissions.length === 1 ? "collaborator" : "collaborators"}
          </span>
        )}
      </div>

      {permissions.length === 0 ? (
        <div className="flex flex-col items-center rounded-md border border-dashed border-border bg-canvas px-4 py-6 text-center">
          <span className="mb-2 grid size-9 place-items-center rounded-full border border-border bg-surface text-muted">
            <Users size={16} aria-hidden="true" />
          </span>
          <p className="text-sm font-medium text-ink">Only you have access</p>
          <p className="mt-1 text-xs text-muted">
            Invite people by email above to collaborate on this document.
          </p>
        </div>
      ) : (
        <ul className="max-h-60 divide-y divide-border overflow-y-auto rounded-md border border-border bg-surface">
          {permissions.map((person) => {
            const isRowPending = pendingUserIds.has(person.userId);
            return (
              <li
                key={person.userId}
                className="flex items-center justify-between gap-3 px-3 py-2.5"
              >
                <div className="flex min-w-0 items-center gap-3">
                  <CollaboratorAvatar person={person} />
                  <div className="min-w-0">
                    <p className="truncate text-sm font-medium text-ink">
                      {person.displayName}
                    </p>
                    <p className="truncate text-xs text-muted">
                      {person.email}
                    </p>
                  </div>
                </div>

                <div className="flex shrink-0 items-center gap-1.5">
                  <RoleSelect
                    name={`role-${person.userId}`}
                    ariaLabel={`Change role for ${person.displayName}`}
                    value={person.role}
                    options={ROLE_OPTIONS}
                    disabled={isRowPending}
                    size="sm"
                    className="w-24"
                    onValueChange={(nextRole) => {
                      if (nextRole !== person.role) {
                        onRoleChange(person, nextRole);
                      }
                    }}
                  />

                  <Tooltip.Root>
                    <Tooltip.Trigger asChild>
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon"
                        disabled={isRowPending}
                        aria-label={`Remove ${person.displayName}`}
                        className="size-8 shrink-0 text-muted hover:bg-red-50 hover:text-danger"
                        onClick={() => void handleRemoveClick(person)}
                      >
                        <Trash2 size={15} aria-hidden="true" />
                      </Button>
                    </Tooltip.Trigger>
                    <Tooltip.Portal>
                      <Tooltip.Content
                        sideOffset={5}
                        className="z-[70] rounded bg-ink px-2 py-1 text-xs text-white"
                      >
                        Remove {person.displayName}
                      </Tooltip.Content>
                    </Tooltip.Portal>
                  </Tooltip.Root>
                </div>
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}
