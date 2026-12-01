import type { components } from '../api/types';

type StatusCheck = components['schemas']['StatusCheck'];
type StatusState = StatusCheck['state'];

// Wanted-2 order from the ticket; the API already returns checks in this order,
// but the page owns the display order so a response change cannot reorder rows.
const CHECK_ORDER: readonly string[] = [
  'library folder',
  'postgres',
  'rabbitmq',
  'outbox-relay',
  'enrichment-consumer',
  'features-consumer',
  'omdb',
  'tmdb',
  'ollama',
  'subtitles',
  'ffmpeg',
  'LocalPlay',
];

const STATE_RANK: Readonly<Record<StatusState, number>> = {
  failing: 0,
  warning: 1,
  off: 2,
  ok: 3,
};

const CHECK_RANK = new Map(CHECK_ORDER.map((name, index) => [name.toLowerCase(), index]));

export function sortStatusChecks(checks: readonly StatusCheck[]): StatusCheck[] {
  return checks
    .map((check, index) => ({ check, index }))
    .sort((left, right) => {
      const byState = STATE_RANK[left.check.state] - STATE_RANK[right.check.state];
      if (byState !== 0) {
        return byState;
      }
      const byName =
        (CHECK_RANK.get(left.check.name.toLowerCase()) ?? CHECK_ORDER.length) -
        (CHECK_RANK.get(right.check.name.toLowerCase()) ?? CHECK_ORDER.length);
      return byName !== 0 ? byName : left.index - right.index;
    })
    .map(({ check }) => check);
}
