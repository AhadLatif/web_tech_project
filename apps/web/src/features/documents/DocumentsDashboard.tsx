import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button } from '@/components/ui/button';
import { ApiError } from '@/lib/apiClient';
import { DocumentCard } from './DocumentCard';
import { DocumentActionDialog } from './DocumentActionDialog';
import { documentsApi, type DocumentSummary } from './documentsApi';

interface SelectedAction {
  document: DocumentSummary;
  action: 'rename' | 'delete';
}

export function DocumentsDashboard() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [selected, setSelected] = useState<SelectedAction | null>(null);

  const owned = useQuery({
    queryKey: ['documents', 'owned'],
    queryFn: documentsApi.getOwned,
  });

  const shared = useQuery({
    queryKey: ['documents', 'shared'],
    queryFn: documentsApi.getShared,
  });

  const create = useMutation({
    mutationFn: () => documentsApi.create(),
    onSuccess: (document) => {
      void queryClient.invalidateQueries({ queryKey: ['documents'] });
      navigate(`/docs/${document.id}`);
    },
  });

  const needsLogin =
    owned.error instanceof ApiError && owned.error.status === 401;

  const onRename = (document: DocumentSummary) =>
    setSelected({ document, action: 'rename' });

  const onDelete = (document: DocumentSummary) =>
    setSelected({ document, action: 'delete' });

  if (needsLogin) {
    return (
      <main className="p-6">
        <p className="text-ink">Sign in to view your documents.</p>
        <Button asChild className="mt-4">
          <Link to="/login">Sign in</Link>
        </Button>
      </main>
    );
  }

  return (
    <main className="min-h-screen bg-canvas p-6">
      <div className="mx-auto max-w-6xl">
        <header className="mb-8 flex items-center justify-between gap-4">
          <h1 className="text-2xl font-semibold text-ink">Documents</h1>

          <Button
            type="button"
            disabled={create.isPending}
            onClick={() => create.mutate()}
          >
            {create.isPending ? 'Creating...' : 'New Document'}
          </Button>
        </header>

        {create.error && (
          <p role="alert" className="mb-4 text-sm text-danger">
            {create.error.message}
          </p>
        )}

        <section className="mb-8">
          <h2 className="mb-4 text-xl font-semibold text-ink">
            Owned by me
          </h2>

          {owned.isPending && <p role="status">Loading documents...</p>}

          {owned.isError && (
            <div role="alert">
              <p className="text-danger">{owned.error.message}</p>
              <Button variant="outline" onClick={() => void owned.refetch()}>
                Retry
              </Button>
            </div>
          )}

          {owned.data?.length === 0 && (
            <p className="text-muted">You have no documents yet.</p>
          )}

          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
            {owned.data?.map((document) => (
              <DocumentCard
                key={document.id}
                document={document}
                role="Owner"
                onRename={onRename}
                onDelete={onDelete}
              />
            ))}
          </div>
        </section>

        <section>
          <h2 className="mb-4 text-xl font-semibold text-ink">
            Shared with me
          </h2>

          {shared.isPending && <p role="status">Loading shared documents...</p>}

          {shared.isError && (
            <div role="alert">
              <p className="text-danger">{shared.error.message}</p>
              <Button variant="outline" onClick={() => void shared.refetch()}>
                Retry
              </Button>
            </div>
          )}

          {shared.data?.length === 0 && (
            <p className="text-muted">No documents have been shared with you.</p>
          )}

          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
            {shared.data?.map((document) => (
              <DocumentCard
                key={document.id}
                document={document}
                role={document.effectiveRole}
                ownerName={document.ownerName}
                onRename={onRename}
                onDelete={onDelete}
              />
            ))}
          </div>
        </section>

        {selected && (
          <DocumentActionDialog
            key={`${selected.document.id}-${selected.action}`}
            document={selected.document}
            action={selected.action}
            onClose={() => setSelected(null)}
          />
        )}
      </div>
    </main>
  );
}