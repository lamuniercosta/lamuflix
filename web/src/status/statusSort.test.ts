import { describe, expect, it } from 'vitest';
import type { components } from '../api/types';
import { sortStatusChecks } from './statusSort';

type StatusCheck = components['schemas']['StatusCheck'];
type State = StatusCheck['state'];

function check(name: string, state: State, kind: StatusCheck['kind'] = 'cheap'): StatusCheck {
  return {
    name,
    kind,
    state,
    summary: `${name} summary`,
    fix: `${name} fix`,
  };
}

describe('sortStatusChecks', () => {
  it('sorts state groups failing, warning, off, ok and keeps Wanted-2 order inside a state', () => {
    const shuffled = [
      check('LocalPlay', 'off'),
      check('subtitles', 'ok'),
      check('omdb', 'warning'),
      check('ffmpeg', 'failing'),
      check('postgres', 'ok'),
      check('rabbitmq', 'warning'),
      check('ollama', 'off'),
      check('library folder', 'failing'),
    ];

    expect(sortStatusChecks(shuffled).map((item) => item.name)).toEqual([
      'library folder',
      'ffmpeg',
      'rabbitmq',
      'omdb',
      'ollama',
      'LocalPlay',
      'postgres',
      'subtitles',
    ]);
  });

  it('does not mutate the response order and places unknown check names after known ones', () => {
    const original = [check('mystery', 'failing'), check('tmdb', 'failing', 'live')];
    const snapshot = [...original];

    const sorted = sortStatusChecks(original);

    expect(sorted.map((item) => item.name)).toEqual(['tmdb', 'mystery']);
    expect(original).toEqual(snapshot);
    expect(sorted).not.toBe(original);
  });
});
