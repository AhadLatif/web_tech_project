import * as Dialog from '@radix-ui/react-dialog';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { toast } from 'sonner';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { documentsApi, type DocumentSummary } from './documentsApi';

const titleSchema = z.object({
  title: z.string().trim().min(1, 'Enter a title.').max(200),
});

type TitleForm = z.infer<typeof titleSchema>;

interface Props {
  document: DocumentSummary;
  action: 'rename' | 'delete';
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
      if (action === 'rename') {
        await documentsApi.rename(document.id, title);
      } else {
        await documentsApi.delete(document.id);
      }
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['documents'] });
      toast.success(action === 'rename' ? 'Document renamed.' : 'Document deleted.');
      onClose();
    },
  });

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
            {action === 'rename' ? 'Rename document' : 'Delete document'}
          </Dialog.Title>

          <Dialog.Description className="mt-2 text-sm text-muted">
            {action === 'rename'
              ? 'Enter a new title for this document.'
              : `Delete "${document.title}"? This cannot be undone.`}
          </Dialog.Description>

          {action === 'rename' && (
            <form
              className="mt-4"
              onSubmit={form.handleSubmit(({ title }) => mutation.mutate(title))}
            >
              <label htmlFor="document-title" className="mb-2 block text-sm text-ink">
                Title
              </label>
              <Input id="document-title" {...form.register('title')} />
              {form.formState.errors.title && (
                <p className="mt-1 text-sm text-danger">
                  {form.formState.errors.title.message}
                </p>
              )}
              <Button className="mt-4" type="submit" disabled={mutation.isPending}>
                Save
              </Button>
            </form>
          )}

          {action === 'delete' && (
            <Button
              className="mt-4"
              variant="destructive"
              type="button"
              disabled={mutation.isPending}
              onClick={() => mutation.mutate('')}
            >
              Delete
            </Button>
          )}

          {mutation.error && (
            <p role="alert" className="mt-3 text-sm text-danger">
              {mutation.error.message}
            </p>
          )}

          <Dialog.Close asChild>
            <Button
              className="mt-3"
              type="button"
              variant="outline"
              disabled={mutation.isPending}
            >
              Cancel
            </Button>
          </Dialog.Close>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}