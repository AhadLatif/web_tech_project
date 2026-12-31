import { render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { App } from './App';

vi.mock('./features/documents/documentsApi', () => ({
  documentsApi: {
    getOwned: vi.fn().mockResolvedValue([]),
    getShared: vi.fn().mockResolvedValue([]),
    create: vi.fn(),
    rename: vi.fn(),
    delete: vi.fn(),
    getById: vi.fn(),
  },
}));

describe('App', () => {
  it('renders the documents dashboard', async () => {
    render(<App />);

    expect(
      await screen.findByRole('heading', { name: 'Documents' }),
    ).toBeInTheDocument();

    expect(screen.getByRole('button', { name: 'New Document' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Owned by me' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Shared with me' })).toBeInTheDocument();

    expect(
      await screen.findByText('You have no documents yet.'),
    ).toBeInTheDocument();
  });
});
