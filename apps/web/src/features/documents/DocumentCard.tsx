import { Link } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import type { DocumentSummary } from './documentsApi';

interface DocumentCardProps {
  document: DocumentSummary;
  role: 'Owner' | 'Editor' | 'Viewer';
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
          to={`/docs/${document.id}`}
          className="break-words text-lg font-semibold text-ink hover:underline"
        >
          {document.title}
        </Link>

        <span className="rounded-md bg-canvas px-2 py-1 text-xs text-muted">
          {role}
        </span>
      </div>

      {ownerName && (
        <p className="mb-2 text-sm text-muted">
          Owner: {ownerName}
        </p>
      )}

      <p className="text-sm text-muted">
        Updated {new Date(document.updatedAt).toLocaleDateString()}
      </p>

      <div className="mt-4 flex gap-2">
        {role !== 'Viewer' && (
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={() => onRename(document)}
          >
            Rename
          </Button>
        )}

        {role === 'Owner' && (
          <Button
            type="button"
            variant="destructive"
            size="sm"
            onClick={() => onDelete(document)}
          >
            Delete
          </Button>
        )}
      </div>
    </article>
  );
}