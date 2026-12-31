import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Routes, Route } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { DocumentsDashboard } from './DocumentsDashboard';
import { documentsApi } from './documentsApi';

vi.mock('./documentsApi', () => ({
  documentsApi: {
    getOwned: vi.fn(),
    getShared: vi.fn(),
    create: vi.fn(),
    rename: vi.fn(),
    delete: vi.fn(),
    getById: vi.fn(),
  },
}));

const sample = {
  id: 'doc-1',
  title: 'Project Notes',
  updatedAt: '2026-12-31T10:00:00Z',
};

function renderDashboard() {
  const client = new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false },
    },
  });

  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/dashboard']}>
        <Routes>
          <Route path="/dashboard" element={<DocumentsDashboard />} />
          <Route path="/docs/:id" element={<p>Editor page</p>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(documentsApi.getOwned).mockResolvedValue([]);
  vi.mocked(documentsApi.getShared).mockResolvedValue([]);
});

describe('DocumentsDashboard', () => {
  it('shows owned documents and confirms deletion', async () => {
    vi.mocked(documentsApi.getOwned).mockResolvedValue([sample]);
    vi.mocked(documentsApi.delete).mockResolvedValue(undefined);

    renderDashboard();

    expect(await screen.findByRole('link', { name: 'Project Notes' }))
      .toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Delete' }));

    const dialog = screen.getByRole('dialog', { name: 'Delete document' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));

    await waitFor(() => {
      expect(documentsApi.delete).toHaveBeenCalledWith('doc-1');
    });
  });

  it('hides editing actions from viewers', async () => {
    vi.mocked(documentsApi.getShared).mockResolvedValue([
      { ...sample, ownerName: 'Test Owner', effectiveRole: 'Viewer' },
    ]);

    renderDashboard();

    expect(await screen.findByRole('link', { name: 'Project Notes' }))
      .toBeInTheDocument();

    expect(screen.queryByRole('button', { name: 'Rename' }))
      .not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Delete' }))
      .not.toBeInTheDocument();
  });

  it('opens the editor after creating a document', async () => {
    vi.mocked(documentsApi.create).mockResolvedValue({
      ...sample,
      ownerId: 'owner-1',
      ownerName: 'Test Owner',
      effectiveRole: 'Owner',
      visibility: 'Private',
      publicRole: 'None',
      createdAt: sample.updatedAt,
    });

    renderDashboard();

    fireEvent.click(screen.getByRole('button', { name: 'New Document' }));

    expect(await screen.findByText('Editor page')).toBeInTheDocument();
    expect(documentsApi.create).toHaveBeenCalled();
  });
});