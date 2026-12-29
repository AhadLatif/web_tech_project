import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { toast } from 'sonner';
import { apiRequest } from '@/lib/apiClient';

type Details = { title: string };

export function DocumentTitle({ id, editable }: { id?: string; editable: boolean }) {
  const [draft, setDraft] = useState<string>();
  const [demoTitle, setDemoTitle] = useState('Campus garden proposal');
  const client = useQueryClient();
  const key = ['editor', id, 'details'];
  const path = '/api/documents/' + encodeURIComponent(id ?? '');
  const details = useQuery({
    queryKey: key,
    queryFn: ({ signal }) => apiRequest<Details>(path, { signal }),
    enabled: !!id,
    retry: false,
    gcTime: 0,
  });
  const user = useQuery({
    queryKey: ['editor', 'me'],
    queryFn: ({ signal }) => apiRequest<{ id: string }>('/api/auth/me', { signal }),
    enabled: !!id && editable,
    retry: false,
    gcTime: 0,
  });
  const rename = useMutation({
    mutationFn: (title: string) =>
      apiRequest<Details>(path, {
        method: 'PATCH',
        body: JSON.stringify({ title }),
      }),
    onSuccess: (data) => client.setQueryData(key, data),
    onError: () => toast.error('Could not rename the document. The previous title was kept.'),
  });
  const title = id ? (details.data?.title ?? 'Document') : demoTitle;
  const canRename = editable && (!id || (!!user.data?.id && !!details.data?.title));
  function save() {
    const value = draft?.trim();
    setDraft(undefined);
    if (!canRename || !value || value === title) return;
    if (id) rename.mutate(value);
    else setDemoTitle(value);
  }
  return (
    <input
      aria-label="Document title"
      className="min-w-0 max-w-md truncate rounded border border-transparent px-1.5 py-1 text-sm font-semibold hover:read-write:border-border focus:outline-primary"
      size={Math.max(12, (draft ?? title).length + 2)}
      maxLength={200}
      readOnly={!canRename || rename.isPending}
      value={rename.isPending ? rename.variables : (draft ?? title)}
      onChange={(e) => setDraft(e.target.value)}
      onBlur={save}
      onKeyDown={(e) => {
        if (e.nativeEvent.isComposing) return;
        if (e.key === 'Enter') e.currentTarget.blur();
        if (e.key === 'Escape') setDraft(undefined);
      }}
    />
  );
}
