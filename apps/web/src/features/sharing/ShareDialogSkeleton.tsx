export function ShareDialogSkeleton() {
  return (
    <div
      role="status"
      aria-label="Loading sharing settings"
      className="space-y-6 py-1"
    >
      <span className="sr-only">Loading sharing settings…</span>

      {/* Invite form placeholder */}
      <div className="space-y-2">
        <div className="h-4 w-28 animate-pulse rounded bg-slate-200" />
        <div className="flex gap-2">
          <div className="h-9 flex-1 animate-pulse rounded-md bg-slate-200" />
          <div className="h-9 w-24 animate-pulse rounded-md bg-slate-200" />
          <div className="h-9 w-20 animate-pulse rounded-md bg-slate-200" />
        </div>
      </div>

      {/* Collaborators list placeholder */}
      <div className="space-y-3 border-t border-border pt-5">
        <div className="h-4 w-36 animate-pulse rounded bg-slate-200" />
        {[0, 1].map((row) => (
          <div key={row} className="flex items-center justify-between gap-3">
            <div className="flex min-w-0 items-center gap-3">
              <div className="size-8 shrink-0 animate-pulse rounded-full bg-slate-200" />
              <div className="space-y-1.5">
                <div className="h-3.5 w-28 animate-pulse rounded bg-slate-200" />
                <div className="h-3 w-40 animate-pulse rounded bg-slate-100" />
              </div>
            </div>
            <div className="flex items-center gap-2">
              <div className="h-8 w-24 animate-pulse rounded-md bg-slate-200" />
              <div className="size-8 animate-pulse rounded-md bg-slate-100" />
            </div>
          </div>
        ))}
      </div>

      {/* General access placeholder */}
      <div className="space-y-3 border-t border-border pt-5">
        <div className="h-4 w-28 animate-pulse rounded bg-slate-200" />
        <div className="flex items-center gap-3">
          <div className="size-9 shrink-0 animate-pulse rounded-full bg-slate-200" />
          <div className="flex-1 space-y-1.5">
            <div className="h-8 w-44 animate-pulse rounded-md bg-slate-200" />
            <div className="h-3 w-64 animate-pulse rounded bg-slate-100" />
          </div>
        </div>
      </div>
    </div>
  );
}
