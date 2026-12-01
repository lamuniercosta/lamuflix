import { useQuery } from '@tanstack/react-query';
import { useId, useState } from 'react';
import { client } from '../api/client';
import type { components } from '../api/types';
import { sortStatusChecks } from './statusSort';
import './StatusPage.css';

type StatusCheck = components['schemas']['StatusCheck'];
type StatusResponse = components['schemas']['StatusResponse'];
type StatusState = StatusCheck['state'];

const STATE_ORDER: readonly StatusState[] = ['failing', 'warning', 'off', 'ok'];
const STATE_LABEL: Readonly<Record<StatusState, string>> = {
  failing: 'Failing',
  warning: 'Warning',
  off: 'Off',
  ok: 'Ok',
};
const STATE_ICON: Readonly<Record<StatusState, string>> = {
  failing: '×',
  warning: '!',
  off: '○',
  ok: '✓',
};

function formatTime(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.valueOf()) ? value : date.toISOString();
}

export default function StatusPage() {
  const titleId = useId();
  const footnoteId = useId();
  const [liveChecks, setLiveChecks] = useState<StatusCheck[]>([]);
  const [livePending, setLivePending] = useState(false);
  const [liveFailed, setLiveFailed] = useState(false);
  const [liveUpdatedAt, setLiveUpdatedAt] = useState<string | null>(null);

  const statusQuery = useQuery<StatusResponse>({
    queryKey: ['status'],
    queryFn: async () => {
      const { data, error } = await client.GET('/api/status');
      if (error !== undefined || data === undefined) {
        throw new Error('Status request did not return a body');
      }
      return data;
    },
    retry: false,
    refetchOnWindowFocus: false,
  });

  const liveByName = new Map(liveChecks.map((check) => [check.name, check] as const));
  const cheap = statusQuery.data?.checks ?? [];
  const checks =
    liveByName.size === 0
      ? cheap
      : [
          ...cheap.map((check) => liveByName.get(check.name) ?? check),
          ...liveChecks.filter((check) => !cheap.some((entry) => entry.name === check.name)),
        ];
  const sorted = sortStatusChecks(checks);
  const groups = STATE_ORDER.map((state) => ({
    state,
    checks: sorted.filter((check) => check.state === state),
  })).filter((group) => group.checks.length > 0);

  async function runLiveChecks() {
    setLivePending(true);
    setLiveFailed(false);
    try {
      const { data, error } = await client.POST('/api/status/live');
      if (error !== undefined || data === undefined) {
        throw new Error('Live status request did not return a body');
      }
      setLiveChecks(data.checks);
      setLiveUpdatedAt(data.checkedAt);
    } catch {
      setLiveFailed(true);
    } finally {
      setLivePending(false);
    }
  }

  const loading = statusQuery.isPending;

  return (
    <section className="status-page" aria-labelledby={titleId}>
      <header className="status-header">
        <div>
          <h1 id={titleId} className="lamu-credit status-title">
            Status
          </h1>
          <p className="status-subtitle">
            Twelve dependency checks. Read-only. Checks run cheap on load; live only on demand.
          </p>
        </div>
        <button
          type="button"
          className="lamu-pill-button status-live-button"
          aria-describedby={footnoteId}
          disabled={loading || livePending}
          onClick={runLiveChecks}
        >
          {livePending ? <span className="status-spinner" aria-hidden="true" /> : null}
          Run live checks
        </button>
      </header>

      <dl className="status-meta">
        <div>
          <dt>Release</dt>
          <dd>{statusQuery.data?.version ?? 'dev'}</dd>
        </div>
        <div>
          <dt>Commit</dt>
          <dd>{statusQuery.data?.commit ?? 'unknown'}</dd>
        </div>
        <div>
          <dt>Key set</dt>
          <dd>{statusQuery.data?.keySet ?? 'unknown'}</dd>
        </div>
      </dl>

      {statusQuery.data !== undefined ? (
        <p className="status-updated">Updated {formatTime(statusQuery.data.checkedAt)}</p>
      ) : null}
      <p className="status-announcement" role="status" aria-live="polite">
        {livePending
          ? 'Running live checks'
          : liveUpdatedAt === null
            ? ''
            : `Live checks updated at ${formatTime(liveUpdatedAt)}`}
      </p>

      {statusQuery.isError ? (
        <div role="alert" className="status-error">
          <p>Could not load status checks.</p>
          <button type="button" onClick={() => void statusQuery.refetch()}>
            Retry status checks
          </button>
        </div>
      ) : null}
      {liveFailed ? (
        <div role="alert" className="status-error">
          <p>Live checks could not be run.</p>
          <button type="button" onClick={() => void runLiveChecks()}>
            Retry live checks
          </button>
        </div>
      ) : null}

      {loading ? (
        <div className="status-skeleton" aria-hidden="true">
          <span />
          <span />
          <span />
        </div>
      ) : null}

      {!loading && checks.length === 0 && statusQuery.data !== undefined ? (
        <p className="status-empty">No checks reported.</p>
      ) : null}

      {!loading && groups.length > 0 ? (
        <div role="list" aria-label="Dependency checks" className="status-checks">
          {groups.map((group) => (
            <div role="presentation" className="status-group" key={group.state}>
              <h2 className="status-group-heading">
                {STATE_LABEL[group.state]} ({group.checks.length})
              </h2>
              {group.checks.map((check) => (
                <article className="status-row" role="listitem" key={`${check.kind}-${check.name}`}>
                  <div className="status-row-top">
                    <span className={`status-chip status-chip--${check.state}`}>
                      <span aria-hidden="true">{STATE_ICON[check.state]}</span>{' '}
                      {STATE_LABEL[check.state]}
                    </span>
                    <span className="status-name">{check.name}</span>
                  </div>
                  <p className="status-summary">{check.summary}</p>
                  <p className="status-fix">Fix: {check.fix}</p>
                  {check.lastResultAt != null ? (
                    <div className="status-last-result">
                      <span>Last result:</span>
                      <time dateTime={check.lastResultAt}>{formatTime(check.lastResultAt)}</time>
                    </div>
                  ) : null}
                </article>
              ))}
            </div>
          ))}
        </div>
      ) : null}

      <p id={footnoteId} className="status-footnote">
        Live checks run only when pressed. No OMDb title lookup or subtitle download is spent.
      </p>
    </section>
  );
}
