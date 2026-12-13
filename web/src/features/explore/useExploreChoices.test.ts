import { act, renderHook, waitFor } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { server } from '../../test/server';
import useExploreChoices, { type UseExploreChoicesOptions } from './useExploreChoices';
import type { OutsideLibraryCard, OutsideLibraryChoice } from './outsideLibraryApi';

const first: OutsideLibraryCard = {
  tmdbId: 100,
  title: 'First Movie',
  releaseYear: 1995,
  posterPath: '/first.jpg',
  reason: 'Recommended for Heat',
  seeds: [],
};
const second: OutsideLibraryCard = { ...first, tmdbId: 200, title: 'Second Movie' };
const third: OutsideLibraryCard = { ...first, tmdbId: 300, title: 'Third Movie' };

function titles(cards: readonly OutsideLibraryCard[]): string[] {
  return cards.map((card) => card.title);
}

function renderChoices(options: UseExploreChoicesOptions) {
  return renderHook((props: UseExploreChoicesOptions) => useExploreChoices(props), {
    initialProps: options,
  });
}

function serveCards(cards: OutsideLibraryCard[]) {
  return {
    sourceCards: cards,
    incomingCards: cards,
    resetKey: 'explore-page-1',
  };
}

const noContent = () => new HttpResponse(null, { status: 204 });

describe('useExploreChoices', () => {
  afterEach(() => {
    vi.useRealTimers();
  });

  it.each([
    ['liked', 'Marked Second Movie as liked · Undo'],
    ['watched', 'Marked Second Movie as watched · Undo'],
    ['notInterested', 'Hidden Second Movie · Undo'],
  ] as const)(
    'sends the unchanged %s choice request and refetches the current page without paging back',
    async (choice: OutsideLibraryChoice, noticeText: string) => {
      const refetchCurrentPage = vi.fn(async () => undefined);
      let body: unknown;
      let pathTmdbId: string | undefined;
      server.use(
        http.put(
          '*/api/recommendations/not-in-library/:tmdbId/choice',
          async ({ request, params }) => {
            body = await request.json();
            pathTmdbId = String(params.tmdbId);
            return noContent();
          },
        ),
      );
      const { result, rerender } = renderChoices({
        ...serveCards([first, second, third]),
        refetchCurrentPage,
      });

      act(() => result.current.handleChoice(second, choice));

      await waitFor(() => expect(body).toEqual({ choice }));
      expect(pathTmdbId).toBe(String(second.tmdbId));
      await waitFor(() => expect(refetchCurrentPage).toHaveBeenCalledTimes(1));
      expect(refetchCurrentPage.mock.calls).toEqual([[]]);
      expect(result.current.notice?.text).toBe(noticeText);
      expect(titles(result.current.cards)).toEqual([first.title, third.title]);

      rerender({
        ...serveCards([first, third]),
        refetchCurrentPage,
      });

      expect(titles(result.current.cards)).toEqual([first.title, third.title]);
      expect(refetchCurrentPage).toHaveBeenCalledTimes(1);
    },
  );

  it('restores the card at its old position when Undo is clicked within 10 seconds', async () => {
    const refetchCurrentPage = vi.fn(async () => undefined);
    let deletes = 0;
    server.use(
      http.put('*/api/recommendations/not-in-library/:tmdbId/choice', noContent),
      http.delete('*/api/recommendations/not-in-library/:tmdbId/choice', () => {
        deletes += 1;
        return noContent();
      }),
    );
    const { result, rerender } = renderChoices({
      ...serveCards([first, second, third]),
      refetchCurrentPage,
    });
    act(() => result.current.handleChoice(second, 'watched'));
    await waitFor(() =>
      expect(result.current.notice?.text).toBe('Marked Second Movie as watched · Undo'),
    );
    expect(titles(result.current.cards)).toEqual([first.title, third.title]);

    act(() => result.current.handleUndo());

    expect(result.current.notice).toBeNull();
    expect(titles(result.current.cards)).toEqual([first.title, second.title, third.title]);
    await waitFor(() => expect(deletes).toBe(1));

    rerender({
      ...serveCards([first, second, third]),
      refetchCurrentPage,
    });

    expect(titles(result.current.cards)).toEqual([first.title, second.title, third.title]);
    expect(result.current.cards.filter((card) => card.tmdbId === second.tmdbId)).toHaveLength(1);
  });

  it('does not restore the card when Undo is clicked after the 10-second window', async () => {
    const refetchCurrentPage = vi.fn(async () => undefined);
    let deletes = 0;
    server.use(
      http.put('*/api/recommendations/not-in-library/:tmdbId/choice', noContent),
      http.delete('*/api/recommendations/not-in-library/:tmdbId/choice', () => {
        deletes += 1;
        return noContent();
      }),
    );
    const { result } = renderChoices({
      ...serveCards([first, second, third]),
      refetchCurrentPage,
    });
    vi.useFakeTimers();
    act(() => result.current.handleChoice(second, 'liked'));
    await act(async () => {
      await vi.advanceTimersByTimeAsync(9_000);
    });
    expect(result.current.notice?.text).toBe('Marked Second Movie as liked · Undo');

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(result.current.notice).toBeNull();

    act(() => result.current.handleUndo());
    await act(async () => {
      await Promise.resolve();
    });

    expect(deletes).toBe(0);
    expect(titles(result.current.cards)).toEqual([first.title, third.title]);
  });
});
