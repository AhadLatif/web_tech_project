import { AlertCircle } from "lucide-react";
import { Button } from "@/components/ui/button";

interface ShareDialogErrorProps {
  message: string;
  isRetrying?: boolean;
  onRetry: () => void;
}

export function ShareDialogError({
  message,
  isRetrying = false,
  onRetry,
}: ShareDialogErrorProps) {
  return (
    <div
      role="alert"
      className="flex flex-col items-center rounded-md border border-border bg-canvas px-4 py-8 text-center"
    >
      <AlertCircle size={22} aria-hidden="true" className="mb-2 text-danger" />
      <p className="text-sm font-medium text-ink">
        Couldn&apos;t load sharing settings
      </p>
      <p className="mt-1 max-w-sm text-xs text-muted">{message}</p>
      <Button
        type="button"
        variant="outline"
        size="sm"
        className="mt-4"
        disabled={isRetrying}
        onClick={onRetry}
      >
        {isRetrying ? "Retrying…" : "Retry"}
      </Button>
    </div>
  );
}
