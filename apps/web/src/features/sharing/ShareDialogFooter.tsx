import { useEffect, useRef, useState } from "react";
import * as Dialog from "@radix-ui/react-dialog";
import { Check, Link2 } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";

interface ShareDialogFooterProps {
  documentId: string;
}

export function ShareDialogFooter({ documentId }: ShareDialogFooterProps) {
  const [copied, setCopied] = useState(false);
  const copyTimerRef = useRef<number | undefined>(undefined);

  useEffect(() => {
    return () => {
      if (copyTimerRef.current !== undefined) {
        window.clearTimeout(copyTimerRef.current);
      }
    };
  }, []);

  async function handleCopyLink() {
    const shareUrl = `${window.location.origin}/docs/${encodeURIComponent(documentId)}`;
    try {
      if (!navigator.clipboard?.writeText) {
        throw new Error("Clipboard unavailable");
      }
      await navigator.clipboard.writeText(shareUrl);
      setCopied(true);
      toast.success("Link copied to clipboard.");
      if (copyTimerRef.current !== undefined) {
        window.clearTimeout(copyTimerRef.current);
      }
      copyTimerRef.current = window.setTimeout(() => setCopied(false), 2000);
    } catch {
      if (copyTimerRef.current !== undefined) {
        window.clearTimeout(copyTimerRef.current);
        copyTimerRef.current = undefined;
      }
      setCopied(false);
      toast.error(
        "Could not copy link. Copy the address from your browser bar instead.",
      );
    }
  }

  return (
    <div className="flex items-center justify-between gap-3 rounded-b-lg border-t border-border bg-canvas/70 px-6 py-3.5">
      <Button
        type="button"
        variant="outline"
        size="sm"
        onClick={handleCopyLink}
      >
        {copied ? (
          <Check size={15} aria-hidden="true" />
        ) : (
          <Link2 size={15} aria-hidden="true" />
        )}
        {copied ? "Copied" : "Copy link"}
      </Button>
      <Dialog.Close asChild>
        <Button type="button" size="sm">
          Done
        </Button>
      </Dialog.Close>
    </div>
  );
}
