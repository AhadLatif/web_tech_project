import type { ReactNode } from "react";

interface AuthLayoutProps {
  title: string;
  subtitle: string;
  showGoogle?: boolean;
  children: ReactNode;
}

export function AuthLayout({
  title,
  subtitle,
  showGoogle = false,
  children,
}: AuthLayoutProps) {
  return (
    <main className="flex min-h-screen items-center justify-center bg-canvas px-4 py-10">
      <section className="w-full max-w-md rounded-xl border border-border bg-surface p-6 shadow-sm sm:p-8">
        <div className="mb-7 text-center">
          <h1 className="text-2xl font-semibold text-ink">{title}</h1>

          <p className="mt-2 text-sm text-muted">{subtitle}</p>
        </div>

        {showGoogle && (
          <div className="mb-5 space-y-5">
            <a
              href="/api/auth/google/login?returnUrl=%2Fdashboard"
              className="flex w-full items-center justify-center rounded-md border border-border px-4 py-2.5 text-sm font-medium text-ink transition-colors hover:bg-canvas"
            >
              Continue with Google
            </a>

            <div className="flex items-center gap-3">
              <div className="flex-1 border-t border-border" />
              <span className="text-xs text-muted">or continue with email</span>
              <div className="flex-1 border-t border-border" />
            </div>
          </div>
        )}

        {children}
      </section>
    </main>
  );
}
