import { lazy, Suspense } from 'react';
import { DocumentsDashboard } from '@/features/documents/DocumentsDashboard';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { Toaster } from 'sonner';
import { Button } from '@/components/ui/button';

const DocumentPage = lazy(() => import('@/features/editor/DocumentPage'));

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: 1,
      refetchOnWindowFocus: false,
    },
  },
});

function PlaceholderPage({ title, owner }: { title: string; owner: string }) {
  return (
    <main className="flex min-h-screen items-center justify-center p-6">
      <div className="w-full max-w-md rounded-lg border border-border bg-surface p-6 shadow-sm">
        <h1 className="text-xl font-semibold text-ink">{title}</h1>
        <p className="mt-2 text-sm text-muted">
          Foundation ready. Feature owner: <span className="font-medium text-ink">{owner}</span>.
        </p>
        <div className="mt-4">
          <Button type="button" variant="outline" onClick={() => window.location.assign('/dashboard')}>
            Go to Dashboard
          </Button>
        </div>
      </div>
    </main>
  );
}

export function App() {
  return (
    <QueryClientProvider client={queryClient}>
      <BrowserRouter>
        <Routes>
          <Route path="/" element={<Navigate to="/dashboard" replace />} />
          <Route path="/login" element={<PlaceholderPage title="Sign In" owner="Member 1 (Auth)" />} />
          <Route
            path="/register"
            element={<PlaceholderPage title="Create Account" owner="Member 1 (Auth)" />}
          />
          <Route
            path="/verify-email"
            element={<PlaceholderPage title="Verify Email" owner="Member 1 (Auth)" />}
          />
          <Route
            path="/dashboard"
            element={<DocumentsDashboard />}
          />
          <Route
            path="/docs/:id"
            element={
              <Suspense fallback={<p role="status" className="p-6 text-muted">Loading editor…</p>}>
                <DocumentPage />
              </Suspense>
            }
          />
        </Routes>
      </BrowserRouter>
      <Toaster richColors position="bottom-right" />
    </QueryClientProvider>
  );
}

export default App;

