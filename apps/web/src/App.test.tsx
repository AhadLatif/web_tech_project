import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { App } from './App';

describe('App', () => {
  it('renders the foundation dashboard shell', () => {
    render(<App />);
    expect(screen.getByText(/WEB Tech Project — Documents/i)).toBeInTheDocument();
  });
});

