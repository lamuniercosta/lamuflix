export const STACK_START_ATTEMPTS = 3;
export const STACK_START_RETRY_DELAY_MS = 15_000;

const TRANSIENT_STARTUP_SIGNALS = [
  'connection reset by peer',
  'connection refused',
  'connection timed out',
  'i/o timeout',
  'tls handshake timeout',
  'temporary failure',
  'no such host',
  'network is unreachable',
  'failed to fetch oauth token',
  'failed to fetch anonymous token',
  'unexpected eof',
  'proxyconnect tcp',
];

export function isTransientStartupFailure(message) {
  const text = String(message ?? '').toLowerCase();
  if (!text) {
    return false;
  }
  return TRANSIENT_STARTUP_SIGNALS.some((signal) => text.includes(signal));
}
