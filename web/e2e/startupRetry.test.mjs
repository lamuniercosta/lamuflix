import { describe, expect, it } from 'vitest';
import { isTransientStartupFailure } from './startupRetry.mjs';

describe('isTransientStartupFailure', () => {
  it('flags the compose-smoke registry connection reset as transient', () => {
    expect(
      isTransientStartupFailure(
        'docker compose up failed: Image docker.io/library/node:26.12-alpine Pulling\n' +
          'Error response from daemon: failed to resolve reference ' +
          '"docker.io/library/node:26.12-alpine": failed to authorize: ' +
          'failed to fetch oauth token: read tcp 10.1.0.6:42474->104.18.43.178:443: ' +
          'read: connection reset by peer',
      ),
    ).toBe(true);
  });

  it('flags registry transport failures as transient', () => {
    expect(isTransientStartupFailure('tls handshake timeout')).toBe(true);
    expect(isTransientStartupFailure('proxyconnect tcp: connection refused')).toBe(true);
    expect(isTransientStartupFailure('i/o timeout')).toBe(true);
    expect(isTransientStartupFailure('temporary failure in name resolution')).toBe(true);
  });

  it('rejects deterministic startup failures', () => {
    expect(
      isTransientStartupFailure(
        'docker compose up failed: Error response from daemon: manifest unknown',
      ),
    ).toBe(false);
    expect(isTransientStartupFailure('no configuration file provided: not found')).toBe(false);
    expect(isTransientStartupFailure('port is already allocated')).toBe(false);
  });

  it('rejects empty input', () => {
    expect(isTransientStartupFailure('')).toBe(false);
    expect(isTransientStartupFailure(null)).toBe(false);
    expect(isTransientStartupFailure(undefined)).toBe(false);
  });
});
