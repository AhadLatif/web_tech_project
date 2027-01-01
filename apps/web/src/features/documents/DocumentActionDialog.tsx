import * as Dialog from "@radix-ui/react-dialog";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { ApiError } from "@/lib/apiClient";
import { documentsApi, type DocumentSummary } from "./documentsApi";

const titleSchema = z.object({
  title: z
    .string()
    .trim()
    .min(1, "Enter a title.")
    .max(200, "Title must be 200 characters or fewer."),
});

type TitleForm = z.infer<typeof titleSchema>;

interface Props {
  document: DocumentSummary;
  action: "rename" | "delete";
  onClose: () => void;
}

export function DocumentActionDialog({ document, action, onClose }: Props) {
  const queryClient = useQueryClient();

  const form = useForm<TitleForm>({
    resolver: zodResolver(titleSchema),
    defaultValues: { title: document.title },
  });

  const mutation = useMutation({
    mutationFn: async (title: string) => {
      if (action === "rename") {
        await documentsApi.rename(document.id, title);
      } else {
        await documentsApi.delete(document.id);
      }
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["documents"] });
      toast.success(
        action === "rename" ? "Document renamed." : "Document deleted.",
      );
      onClose();
    },
  });

  const errorMessage =
    mutation.error instanceof ApiError
      ? (mutation.error.problem?.errors?.title?.[0] ?? mutation.error.message)
      : mutation.error?.message;

  return (
    <Dialog.Root
      open
      onOpenChange={(open) => {
        if (!open && !mutation.isPending) onClose();
      }}
    >
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-40 bg-black/40" />
        <Dialog.Content className="fixed left-1/2 top-1/2 z-50 w-[calc(100%-2rem)] max-w-md -translate-x-1/2 -translate-y-1/2 rounded-lg border border-border bg-surface p-6 shadow-lg">
          <Dialog.Title className="text-lg font-semibold text-ink">
            {action === "rename" ? "Rename document" : "Delete document"}
          </Dialog.Title>

          <Dialog.Description className="mt-2 text-sm text-muted">
            {action === "rename"
              ? "Enter a new title for this document."
              : `Delete "${document.title}"? This cannot be undone.`}
          </Dialog.Description>

          {action === "rename" ? (
            <form
              onSubmit={form.handleSubmit(({ title }) =>
                mutation.mutate(title),
              )}
            >
              <label
                htmlFor="document-title"
                className="mb-2 mt-4 block text-sm text-ink"
              >
                Title
              </label>
              <Input
                id="document-title"
                maxLength={200}
                autoFocus
                {...form.register("title")}
              />
              {form.formState.errors.title && (
                <p className="mt-1 text-sm text-danger">
                  {form.formState.errors.title.message}
                </p>
              )}
              <div className="mt-6 flex justify-end gap-2">
                <Dialog.Close asChild>
                  <Button
                    type="button"
                    variant="outline"
                    disabled={mutation.isPending}
                  >
                    Cancel
                  </Button>
                </Dialog.Close>
                <Button type="submit" disabled={mutation.isPending}>
                  {mutation.isPending ? "Saving…" : "Save"}
                </Button>
              </div>
            </form>
          ) : (
            <div className="mt-6 flex justify-end gap-2">
              <Dialog.Close asChild>
                <Button
                  type="button"
                  variant="outline"
                  disabled={mutation.isPending}
                >
                  Cancel
                </Button>
              </Dialog.Close>
              <Button
                type="button"
                variant="destructive"
                disabled={mutation.isPending}
                onClick={() => mutation.mutate("")}
              >
                {mutation.isPending ? "Deleting…" : "Delete"}
              </Button>
            </div>
          )}

          {errorMessage && (
            <p role="alert" className="mt-3 text-sm text-danger">
              {errorMessage}
            </p>
          )}
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
