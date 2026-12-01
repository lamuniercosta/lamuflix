import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { createOpenApiHttp } from 'openapi-msw';
import type { ReactNode } from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { components, paths } from './api/types';
import App from './App';
import { server } from './test/server';

type StatusResponse = components['schemas']['StatusResponse'];

const http = createOpenApiHttp<paths>({ baseUrl: '*' });

const status: StatusResponse = {
  checks: [
    {
      name: 'library folder',
      kind: 'cheap',
      state: 'ok',
      summary: 'Library folder is available.',
      fix: 'Set Library:RootPath to an absolute folder that exists and is readable.',
    },
  ],
  checkedAt: '2026-12-01T10:00:00Z',
  version: 'v1.2.3',
  commit: 'abcdef1234567890',
  keySet: 'test',
};

function renderApp() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  function Wrapper({ children }: { children: ReactNode }) {
    return <QueryClientProvider client={client}>{children}</QueryClientProvider>;
  }
  return render(<App />, { wrapper: Wrapper });
}

afterEach(() => {
  window.history.replaceState({}, '', '/');
  cleanup();
});

describe('App status route', () => {
  it('shows a Status nav link and renders the Status page at /status', async () => {
    const getStatus = vi.fn();
    server.use(
      http.get('/api/status', () => {
        getStatus();
        return HttpResponse.json(status);
      }),
    );
    window.history.replaceState({}, '', '/status');

    renderApp();

    const link = screen.getByRole('link', { name: 'Status' });
    expect(link).toHaveAttribute('href', '/status');
    expect(link).toHaveAttribute('aria-current', 'page');
    expect(await screen.findByRole('heading', { name: 'Status', level: 1 })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Run live checks' })).toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Movies' })).not.toBeInTheDocument();
    expect(screen.queryByRole('searchbox', { name: 'Search titles' })).not.toBeInTheDocument();
    expect(getStatus).toHaveBeenCalled();
  });

  it('leaves the library tab active on the library route', () => {
    server.use(http.get('/api/status', () => HttpResponse.json(status)));

    renderApp();

    expect(screen.getByRole('link', { name: 'Library' })).toHaveAttribute('aria-current', 'page');
    expect(screen.getByRole('link', { name: 'Status' })).not.toHaveAttribute('aria-current');
  });
});
