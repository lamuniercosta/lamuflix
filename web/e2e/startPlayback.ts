import { expect, type Locator } from '@playwright/test';
import { LOADING_COPY, PREPARING_COPY } from '../src/features/playback/playerCopy';

type PlaybackState = 'playing' | 'starting' | 'stopped';

/**
 * The player shows its loading or preparing line for as long as autoplay can still begin. Both
 * facts are read in one browser task, so the answer cannot mix two moments.
 */
async function playbackState(region: Locator): Promise<PlaybackState> {
  return region.evaluate(
    (element, startingCopy): PlaybackState => {
      const video = element.querySelector('video');
      if (video && !video.paused) return 'playing';
      const status = element.querySelector('.browser-player-state')?.textContent ?? '';
      return !video || startingCopy.some((copy) => status.includes(copy)) ? 'starting' : 'stopped';
    },
    [LOADING_COPY, PREPARING_COPY],
  );
}

/**
 * Leaves the player playing. Autoplay gets to finish starting first: a Play click aimed at a video
 * that starts in the meantime lands on Pause and stops it. Play is clicked only when the player has
 * settled without playing: autoplay was refused, or the video was paused or ended.
 */
export async function startPlayback(region: Locator, timeout: number): Promise<void> {
  const video = region.locator('video');
  await expect(video).toBeVisible({ timeout });
  let clicked = false;
  await expect
    .poll(
      async () => {
        const state = await playbackState(region);
        if (state === 'playing') {
          return true;
        }
        if (state === 'stopped' && !clicked) {
          clicked = true;
          await region.getByRole('button', { name: /^play$/i }).click({ timeout });
          return true;
        }
        return false;
      },
      { timeout },
    )
    .toBe(true);
  await expect
    .poll(async () => video.evaluate((element) => (element as HTMLVideoElement).paused), {
      timeout,
    })
    .toBe(false);
}
