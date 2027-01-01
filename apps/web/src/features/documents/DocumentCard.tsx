import * as DropdownMenu from "@radix-ui/react-dropdown-menu";
import { Link } from "react-router-dom";
import { Button } from "@/components/ui/button";
import type { DocumentSummary } from "./documentsApi";

interface DocumentCardProps {
  document: DocumentSummary;
  role: "Owner" | "Editor" | "Viewer";
  ownerName?: string;
  onRename: (document: DocumentSummary) => void;
  onDelete: (document: DocumentSummary) => void;
}

export function DocumentCard({
  document,
  role,
  ownerName,
  onRename,
  onDelete,
}: DocumentCardProps) {
  return (
    <article className="rounded-lg border border-border bg-surface p-5 shadow-sm">
      <div className="mb-4 flex items-start justify-between gap-3">
        <Link
          to={`/docs/${encodeURIComponent(document.id)}`}
          className="break-words text-lg font-semibold text-ink hover:underline"
        >
          {document.title}
        </Link>

        <span className="rounded-md bg-canvas px-2 py-1 text-xs text-muted">
          {role}
        </span>
      </div>

      {ownerName && (
        <p className="mb-2 text-sm text-muted">Owner: {ownerName}</p>
      )}

      <p className="text-sm text-muted">
        Updated{" "}
        <time dateTime={document.updatedAt}>
          {new Date(document.updatedAt).toLocaleDateString()}
        </time>
      </p>

      {role !== "Viewer" && (
        <div className="mt-4">
          <DropdownMenu.Root>
            <DropdownMenu.Trigger asChild>
              <Button type="button" variant="outline" size="sm">
                Actions
              </Button>
            </DropdownMenu.Trigger>

            <DropdownMenu.Portal>
              <DropdownMenu.Content
                align="end"
                sideOffset={4}
                className="z-50 min-w-32 rounded-md border border-border bg-surface p-1 shadow-md"
              >
                <DropdownMenu.Item
                  className="cursor-pointer rounded px-3 py-2 text-sm text-ink outline-none data-[highlighted]:bg-canvas"
                  onSelect={() => onRename(document)}
                >
                  Rename
                </DropdownMenu.Item>

                {role === "Owner" && (
                  <DropdownMenu.Item
                    className="cursor-pointer rounded px-3 py-2 text-sm text-danger outline-none data-[highlighted]:bg-canvas"
                    onSelect={() => onDelete(document)}
                  >
                    Delete
                  </DropdownMenu.Item>
                )}
              </DropdownMenu.Content>
            </DropdownMenu.Portal>
          </DropdownMenu.Root>
        </div>
      )}
    </article>
  );
}
