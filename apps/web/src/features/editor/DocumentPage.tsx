/// <reference types="vite/client" />
import { useEffect, useState } from 'react';
import { Link, Navigate, useParams } from 'react-router-dom';
import { toast } from 'sonner';
import { createDemoHub } from './providers/demoHub';
import { Button } from '@/components/ui/button';
import { createSignalRYjsProvider, type SyncState } from './providers/SignalRYjsProvider';
import { DocumentEditor } from './DocumentEditor';

type Provider = ReturnType<typeof createSignalRYjsProvider>;
type Session = { state: SyncState; provider?: Provider };

function SharedDocument({ id, retry }: { id: string; retry: () => void }) {
  const demo = import.meta.env.DEV && id === 'presence-demo';
  const [session, setSession] = useState<Session>();

  useEffect(() => {
    let disposed = false;
    const provider: Provider = createSignalRYjsProvider(
      id,
      (state) => {
        if (disposed) return;
        if (state.phase === 'revoked') toast.error('You no longer have access to this document.');
        // Mount only after initial sync. Keep the same Y.Doc through reconnects.
        setSession((previous) => ({
          state,
          provider: state.phase === 'ready' ? provider : previous?.provider,
        }));
      },
      demo ? createDemoHub(() => provider.doc) : undefined,
    );
    // StrictMode may immediately clean up the first effect before a real mount.
    queueMicrotask(() => {
      if (!disposed) void provider.start();
    });
    return () => {
      disposed = true;
      void provider.destroy().catch(console.error);
    };
  }, [id, demo]);

  const pending = session?.state.pending ?? 0;
  useEffect(() => {
    if (!pending) return;
    function warn(event: BeforeUnloadEvent) {
      event.preventDefault();
      event.returnValue = true;
    }
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [pending]);

  if (session?.state.phase === 'revoked') return <Navigate to="/dashboard" replace />;
  const failed = session?.state.phase === 'error';
  if (!session?.provider && !failed) {
    return (
      <main className="mx-auto mt-6 max-w-[816px] rounded-lg border border-border bg-surface p-12">
        <p role="status">Opening document…</p>
        <div className="mt-6 h-6 w-2/3 animate-pulse rounded bg-slate-100" />
        <div className="mt-4 h-24 animate-pulse rounded bg-slate-100" />
      </main>
    );
  }

  function retryConnection() {
    if (!pending || window.confirm('Discard unsaved edits and reload the server copy?')) retry();
  }

  return (
    <>
      {failed && (
        <div
          role="alert"
          className="flex flex-wrap items-center justify-center gap-3 bg-amber-50 p-3 text-sm"
        >
          {pending
            ? 'Some edits may be unsaved. Copy your text before retrying.'
            : 'Could not sync this document. Check your connection and access.'}
          <Button size="sm" onClick={retryConnection}>
            Retry
          </Button>
          {!session?.provider && (
            <Link className="underline" to="/dashboard">
              Back to dashboard
            </Link>
          )}
        </div>
      )}
      {session?.provider && (
        <DocumentEditor
          live={{
            id,
            demo,
            doc: session.provider.doc,
            awareness: session.provider.awareness,
            state: session.state,
          }}
        />
      )}
    </>
  );
}

export default function DocumentPage() {
  const { id } = useParams();
  const [attempt, setAttempt] = useState(0);
  if (!id) return <Navigate to="/dashboard" replace />;
  if (import.meta.env.DEV && id === 'demo') return <DocumentEditor />;
  return <SharedDocument key={id + ':' + attempt} id={id} retry={() => setAttempt((n) => n + 1)} />;
}
