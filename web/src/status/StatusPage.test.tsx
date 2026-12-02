import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { createOpenApiHttp } from 'openapi-msw';
import type { ReactNode } from 'react';
import { describe, expect, it, vi } from 'vitest';
import type { components, paths } from '../api/types';
import { server } from '../test/server';
import StatusPage from './StatusPage';

type StatusCheck = components['schemas']['StatusCheck'];
type StatusResponse = components['schemas']['StatusResponse'];

const http = createOpenApiHttp<paths>({ baseUrl: '*' });

function check(
  name: string,
  state: StatusCheck['state'],
  summary: string,
  fix: string,
  overrides: Partial<StatusCheck> = {},
): StatusCheck {
  return { name, kind: 'cheap', state, summary, fix, ...overrides };
}

function response(checks: StatusCheck[]): StatusResponse {
  return {
    checks,
    checkedAt: '2026-12-01T10:00:00Z',
    version: 'v1.2.3',
    commit: 'abcdef1234567890',
    keySet: 'test',
  };
}

const CHEAP_CHECKS = [
  check(
    'library folder',
    'failing',
    'Library:RootPath folder does not exist.',
    'Set Library:RootPath to an absolute folder that exists and is readable.',
  ),
  check(
    'postgres',
    'warning',
    'The database answered slowly.',
    'Check the database connection string and that Postgres is running.',
  ),
  check(
    'rabbitmq',
    'off',
    'RabbitMQ is not enabled by configuration.',
    'Check RabbitMq:HostName and that the broker is running.',
  ),
  check('omdb', 'ok', 'Omdb:ApiKey is configured.', 'Check Omdb:ApiKey.', {
    lastResultAt: '2026-11-30T22:15:00Z',
  }),
  check('tmdb', 'ok', 'Tmdb:ApiKey is configured.', 'Check Tmdb:Enabled and Tmdb:ApiKey.'),
];

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  function Wrapper({ children }: { children: ReactNode }) {
    return <QueryClientProvider client={client}>{children}</QueryClientProvider>;
  }
  return render(<StatusPage />, { wrapper: Wrapper });
}

function checksList() {
  return screen.findByRole('list', { name: 'Dependency checks' });
}

describe('StatusPage', () => {
  it('renders every check with its state, summary, fix and last result, sorted by state', async () => {
    server.use(http.get('/api/status', () => HttpResponse.json(response(CHEAP_CHECKS))));

    renderPage();

    expect(await screen.findByRole('heading', { name: 'Status', level: 1 })).toBeInTheDocument();
    const list = await checksList();
    const rows = within(list).getAllByRole('listitem');
    expect(rows).toHaveLength(5);
    expect(rows[0]).toHaveTextContent('Failing');
    expect(rows[0]).toHaveTextContent('library folder');
    expect(rows[0]).toHaveTextContent('Library:RootPath folder does not exist.');
    expect(rows[0]).toHaveTextContent(
      'Fix: Set Library:RootPath to an absolute folder that exists and is readable.',
    );
    expect(rows[1]).toHaveTextContent('Warning');
    expect(rows[2]).toHaveTextContent('Off');
    expect(rows[3]).toHaveTextContent('Ok');
    expect(rows[3]).toHaveTextContent('Last result:');
    expect(within(rows[3]).getByText('Last result:').nextSibling).toHaveTextContent('2026');
    expect(rows[4]).toHaveTextContent('tmdb');
  });

  it('shows the version, commit and key set from the generated contract', async () => {
    server.use(http.get('/api/status', () => HttpResponse.json(response(CHEAP_CHECKS))));

    renderPage();

    expect(await screen.findByText('v1.2.3')).toBeInTheDocument();
    expect(screen.getByText('abcdef1234567890')).toBeInTheDocument();
    expect(screen.getByText('test')).toBeInTheDocument();
  });

  it('calls POST /api/status/live and updates live rows while keeping cheap rows', async () => {
    const liveCheck = check(
      'tmdb',
      'failing',
      'The TMDb configuration check timed out after 5 seconds.',
      'Check Tmdb:Enabled and Tmdb:ApiKey.',
      { kind: 'live' },
    );
    const liveHandler = vi.fn();
    server.use(
      http.get('/api/status', () => HttpResponse.json(response(CHEAP_CHECKS))),
      http.post('/api/status/live', () => {
        liveHandler();
        return HttpResponse.json(response([liveCheck]));
      }),
    );

    renderPage();
    await screen.findByText('Library:RootPath folder does not exist.');
    const button = screen.getByRole('button', { name: 'Run live checks' });
    expect(button).toBeEnabled();
    fireEvent.click(button);

    expect(
      await screen.findByText('The TMDb configuration check timed out after 5 seconds.'),
    ).toBeInTheDocument();
    expect(liveHandler).toHaveBeenCalledTimes(1);
    expect(screen.getByText('Library:RootPath folder does not exist.')).toBeInTheDocument();
    expect(await screen.findByText(/Live checks updated/)).toBeInTheDocument();
    const list = await checksList();
    expect(within(list).getAllByRole('listitem')).toHaveLength(5);
    expect(within(list).getAllByText('tmdb')).toHaveLength(1);
    expect(screen.queryByText('Tmdb:ApiKey is configured.')).not.toBeInTheDocument();
  });

  it('offers a retry when the cheap status request fails', async () => {
    let attempts = 0;
    server.use(
      http.get('/api/status', () => {
        attempts += 1;
        return attempts === 1
          ? new HttpResponse(null, { status: 500 })
          : HttpResponse.json(response(CHEAP_CHECKS));
      }),
    );

    renderPage();

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load status checks.');
    fireEvent.click(screen.getByRole('button', { name: 'Retry status checks' }));

    expect(await screen.findByRole('list', { name: 'Dependency checks' })).toBeInTheDocument();
    expect(attempts).toBe(2);
  });

  it('shows a direction when the response has no checks', async () => {
    server.use(http.get('/api/status', () => HttpResponse.json(response([]))));

    renderPage();

    expect(await screen.findByText('No checks reported.')).toBeInTheDocument();
  });
});
