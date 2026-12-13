import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import type { ReactNode } from 'react';
import { beforeEach, afterEach, describe, expect, it, vi } from 'vitest';
import { problemDetails } from '../../mocks/fixtures';
import { server } from '../../test/server';
import { __resetMovieFeedbackStore } from '../../library/movieFeedbackStore';
import { __resetWatchlistStore } from '../../library/watchlistStore';
import ForYouPage from './ForYouPage';
import OutsideLibrarySection from './OutsideLibrarySection';
import { outsideLibraryQueryKey } from '../explore/outsideLibraryApi';
import type { OutsideLibraryCard, OutsideLibraryResponse } from '../explore/outsideLibraryApi';

const card: OutsideLibraryCard = {
  tmdbId: 945961,
  title: 'Outside Library Movie',
  releaseYear: 1995,
  posterPath: '/outside-library.jpg',
  reason: 'Recommended for Heat and Collateral',
  seeds: [],
};

function renderWithQuery(children: ReactNode) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={queryClient}>{children}</QueryClientProvider>);
}

function deferred<T = OutsideLibraryResponse>() {
  let release!: (body: T) => void;
  const promise = new Promise<T>((resolve) => {
    release = resolve;
  });
  return { promise, release };
}

function outsideResponse(
  cards: OutsideLibraryCard[],
  page = 1,
  totalCount?: number,
): OutsideLibraryResponse {
  return {
    items: cards,
    page,
    pageSize: 20,
    totalCount: totalCount ?? cards.length,
    facets: { seeds: [], decades: [] },
  };
}

function heading() {
  return screen.queryByRole('heading', { level: 2, name: 'Not in your library yet' });
}

describe('OutsideLibrarySection', () => {
  beforeEach(() => {
    __resetMovieFeedbackStore();
    __resetWatchlistStore();
  });

  it('renders a distinct read-only card with poster, year, plain-text copy, safe link and credit', async () => {
    // arrange
    server.use(
      http.get('*/api/recommendations/not-in-library', () =>
        HttpResponse.json(outsideResponse([card])),
      ),
    );

    // act
    renderWithQuery(<OutsideLibrarySection />);
    const section = await screen.findByRole('region', { name: 'Not in your library yet' });

    // assert
    expect(heading()).toBeInTheDocument();
    const item = within(section).getByRole('listitem');
    expect(within(item).getByRole('heading', { level: 3 }).textContent).toBe(card.title);
    expect(within(item).getByText(card.reason)).toBeInTheDocument();
    expect(within(item).getByText('1995')).toBeInTheDocument();
    expect(within(item).getByRole('img')).toHaveAttribute(
      'src',
      'https://image.tmdb.org/t/p/w500/outside-library.jpg',
    );
    const link = within(item).getByRole('link', {
      name: 'View Outside Library Movie on TMDB (opens in a new tab)',
    });
    expect(link).toHaveAttribute('href', 'https://www.themoviedb.org/movie/945961');
    expect(link).toHaveAttribute('target', '_blank');
    expect(link).toHaveAttribute('rel', 'noopener noreferrer');
    expect(
      within(item)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['👍 Liked it', '✓ Watched it', '✕ Not interested']);
    expect(within(item).getAllByRole('link')).toEqual([link]);
    expect(item.innerHTML).not.toContain('/movies/');
    expect(
      screen.getByText(/not endorsed, certified, or otherwise approved by TMDB/),
    ).toBeVisible();
    expect(screen.getByRole('link', { name: 'TMDB API terms of use' })).toHaveAttribute(
      'href',
      'https://www.themoviedb.org/api-terms-of-use',
    );
  });

  it('renders nullable metadata with a poster fallback and markup-bearing text as text', async () => {
    // arrange
    const hostile: OutsideLibraryCard = {
      tmdbId: 12,
      title: '<img src=x onerror=alert(1)>Dune',
      releaseYear: null,
      posterPath: '/../secret.jpg',
      reason: '<b>Recommended</b> for Dune and Arrival',
      seeds: [],
    };
    server.use(
      http.get('*/api/recommendations/not-in-library', () =>
        HttpResponse.json(outsideResponse([hostile])),
      ),
    );

    // act
    renderWithQuery(<OutsideLibrarySection />);
    const item = await screen.findByRole('listitem');

    // assert
    expect(within(item).getByRole('heading', { level: 3 }).textContent).toBe(hostile.title);
    expect(within(item).getByText(hostile.reason)).toBeInTheDocument();
    expect(within(item).queryByRole('img')).not.toBeInTheDocument();
    expect(within(item).getByText('Poster unavailable')).toBeInTheDocument();
    expect(item.querySelector('img, b')).toBeNull();
  });

  it('renders only the API-admitted survivors in their delivered order', async () => {
    // arrange
    const survivors: OutsideLibraryCard[] = [
      { ...card, tmdbId: 945961 },
      { ...card, tmdbId: 945971, title: 'Next Eligible Survivor', posterPath: null },
      { ...card, tmdbId: 945972, title: 'Collection Representative' },
    ];
    server.use(
      http.get('*/api/recommendations/not-in-library', () =>
        HttpResponse.json(outsideResponse(survivors)),
      ),
    );

    // act
    renderWithQuery(<OutsideLibrarySection />);
    const section = await screen.findByRole('region', { name: 'Not in your library yet' });

    // assert
    expect(
      within(section)
        .getAllByRole('listitem')
        .map((item) => within(item).getByRole('heading', { level: 3 }).textContent),
    ).toEqual(survivors.map((survivor) => survivor.title));
    expect(within(section).queryByText('Below Floor Contender')).not.toBeInTheDocument();
    expect(within(section).queryByText('Collection Follow-up')).not.toBeInTheDocument();
  });

  it.each(['Tmdb Enabled false', 'blank Tmdb ApiKey'])(
    'stays hidden for the %s API 200 [] response',
    async () => {
      // arrange
      server.use(
        http.get('*/api/recommendations/not-in-library', () =>
          HttpResponse.json(outsideResponse([])),
        ),
      );

      // act
      renderWithQuery(<OutsideLibrarySection />);
      await waitFor(() => expect(screen.queryByRole('listitem')).not.toBeInTheDocument());

      // assert
      expect(heading()).not.toBeInTheDocument();
    },
  );

  it('stays hidden while the independent request is loading', async () => {
    // arrange
    const gate = deferred();
    server.use(
      http.get('*/api/recommendations/not-in-library', async () =>
        HttpResponse.json(await gate.promise),
      ),
    );

    // act
    renderWithQuery(<OutsideLibrarySection />);

    // assert
    expect(heading()).not.toBeInTheDocument();
    gate.release(outsideResponse([card]));
    expect(await screen.findByRole('region', { name: 'Not in your library yet' })).toBeVisible();
  });

  it('stays hidden when the independent request fails', async () => {
    // arrange
    server.use(
      http.get('*/api/recommendations/not-in-library', () =>
        HttpResponse.json(problemDetails(503), { status: 503 }),
      ),
    );

    // act
    renderWithQuery(<OutsideLibrarySection />);
    await waitFor(() => expect(screen.queryByRole('listitem')).not.toBeInTheDocument());

    // assert
    expect(heading()).not.toBeInTheDocument();
  });
});

describe('OutsideLibrarySection choices and Undo notice', () => {
  afterEach(() => {
    vi.useRealTimers();
  });

  function serve(cards: OutsideLibraryCard[]) {
    let current = outsideResponse(cards);
    server.use(http.get('*/api/recommendations/not-in-library', () => HttpResponse.json(current)));
    return { replace: (next: OutsideLibraryCard[]) => (current = outsideResponse(next)) };
  }

  const noContent = () => new HttpResponse(null, { status: 204 });

  async function renderCards(cards: OutsideLibraryCard[]) {
    serve(cards);
    renderWithQuery(<OutsideLibrarySection />);
    await screen.findByRole('region', { name: 'Not in your library yet' });
  }

  function choiceButtons(title: string) {
    const item = screen
      .getAllByRole('listitem')
      .find((candidate) => within(candidate).queryByRole('heading', { name: title, level: 3 }));
    if (!item) {
      throw new Error(`Missing card for ${title}`);
    }
    return {
      item,
      liked: within(item).getByRole('button', { name: `👍 Liked it ${title}` }),
      watched: within(item).getByRole('button', { name: `✓ Watched it ${title}` }),
      notInterested: within(item).getByRole('button', { name: `✕ Not interested ${title}` }),
    };
  }

  function notice(text: string) {
    const element = screen.getByText(text, { selector: '.outside-library-notice-text' });
    const container = element.closest('[role="status"]');
    if (!container) {
      throw new Error('Notice is not in a polite live region');
    }
    return {
      container,
      undo: within(container as HTMLElement).getByRole('button', { name: 'Undo' }),
    };
  }

  it('uses exact icon, label and title-qualified accessible names with a focusable polite Undo notice', async () => {
    // arrange
    await renderCards([card]);
    server.use(http.put('*/api/recommendations/not-in-library/:tmdbId/choice', noContent));
    const controls = choiceButtons(card.title);
    expect(controls.liked).toHaveTextContent('👍 Liked it');
    expect(controls.watched).toHaveTextContent('✓ Watched it');
    expect(controls.notInterested).toHaveTextContent('✕ Not interested');

    // act
    fireEvent.click(controls.liked);
    const active = notice(`Marked ${card.title} as liked · Undo`);
    active.undo.focus();

    // assert
    expect(active.container).toHaveAttribute('aria-live', 'polite');
    expect(active.undo).toHaveFocus();
    expect(screen.queryByRole('heading', { name: card.title, level: 3 })).not.toBeInTheDocument();
  });

  it.each([
    ['liked', '👍 Liked it', `Marked ${card.title} as liked · Undo`],
    ['watched', '✓ Watched it', `Marked ${card.title} as watched · Undo`],
    ['notInterested', '✕ Not interested', `Hidden ${card.title} · Undo`],
  ])('sends the exact %s payload and shows the exact notice', async (choice, label, copy) => {
    // arrange
    await renderCards([card]);
    let body: unknown;
    server.use(
      http.put(
        '*/api/recommendations/not-in-library/:tmdbId/choice',
        async ({ request, params }) => {
          body = await request.json();
          expect(params.tmdbId).toBe(String(card.tmdbId));
          return noContent();
        },
      ),
    );

    // act
    fireEvent.click(
      within(screen.getByRole('listitem')).getByRole('button', { name: `${label} ${card.title}` }),
    );

    // assert
    await waitFor(() => expect(body).toEqual({ choice }));
    expect(notice(copy).container).toBeVisible();
  });

  it('clears the owning notice and restores only the failed card with an independent error', async () => {
    // arrange
    const failure = deferred<void>();
    const other = { ...card, tmdbId: 945971, title: 'Second Outside Library Movie' };
    await renderCards([card, other]);
    server.use(
      http.put('*/api/recommendations/not-in-library/:tmdbId/choice', async ({ request }) => {
        const body = (await request.json()) as { choice?: string };
        if (body.choice === 'liked') {
          return await failure.promise.then(() =>
            HttpResponse.json(problemDetails(500), { status: 500 }),
          );
        }
        return noContent();
      }),
    );

    // act
    fireEvent.click(choiceButtons(card.title).liked);
    fireEvent.click(choiceButtons(other.title).watched);
    await waitFor(() =>
      expect(notice(`Marked ${other.title} as watched · Undo`).container).toBeVisible(),
    );
    failure.release(undefined);

    // assert
    await waitFor(() =>
      expect(choiceButtons(card.title).item).toHaveTextContent('Choice was not saved'),
    );
    expect(notice(`Marked ${other.title} as watched · Undo`).container).toBeVisible();
    expect(screen.queryByText(`Marked ${card.title} as liked · Undo`)).not.toBeInTheDocument();
  });

  it('keeps the newer notice when a superseded PUT fails and isolates same-named cards by ID', async () => {
    // arrange
    const failure = deferred<void>();
    const sameName = { ...card, tmdbId: 945972, posterPath: null };
    await renderCards([card, sameName]);
    server.use(
      http.put('*/api/recommendations/not-in-library/:tmdbId/choice', async ({ request }) => {
        const body = (await request.json()) as { choice?: string };
        if (body.choice === 'watched') {
          return await failure.promise.then(() =>
            HttpResponse.json(problemDetails(500), { status: 500 }),
          );
        }
        return noContent();
      }),
    );
    fireEvent.click(choiceButtons(card.title).watched);

    // act
    fireEvent.click(choiceButtons(sameName.title).liked);
    await waitFor(() =>
      expect(notice(`Marked ${card.title} as liked · Undo`).container).toBeVisible(),
    );
    failure.release(undefined);

    // assert
    await waitFor(() =>
      expect(choiceButtons(card.title).item).toHaveTextContent('Choice was not saved'),
    );
    expect(notice(`Marked ${card.title} as liked · Undo`).container).toBeVisible();
    expect(screen.getAllByRole('heading', { name: card.title, level: 3 })).toHaveLength(1);
  });

  it('resets the ten-second window on a newer choice and expires the notice', async () => {
    // arrange
    const other = { ...card, tmdbId: 945971, title: 'Second Outside Library Movie' };
    await renderCards([card, other]);
    vi.useFakeTimers();
    server.use(http.put('*/api/recommendations/not-in-library/:tmdbId/choice', noContent));
    fireEvent.click(choiceButtons(card.title).liked);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(9_000);
    });
    expect(notice(`Marked ${card.title} as liked · Undo`).container).toBeVisible();

    // act
    fireEvent.click(choiceButtons(other.title).watched);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(9_000);
    });

    // assert
    expect(notice(`Marked ${other.title} as watched · Undo`).container).toBeVisible();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(screen.queryByRole('button', { name: 'Undo' })).not.toBeInTheDocument();
  });

  it('keeps the notice and heading when the last card leaves and the row refetches empty', async () => {
    // arrange
    const feed = serve([card]);
    renderWithQuery(<OutsideLibrarySection />);
    await screen.findByRole('listitem');
    server.use(http.put('*/api/recommendations/not-in-library/:tmdbId/choice', noContent));
    const button = choiceButtons(card.title).notInterested;
    feed.replace([]);

    // act
    fireEvent.click(button);

    // assert
    expect(heading()).toBeInTheDocument();
    expect(notice(`Hidden ${card.title} · Undo`).container).toBeVisible();
    expect(screen.queryByRole('listitem')).not.toBeInTheDocument();
    await waitFor(() => expect(heading()).toBeInTheDocument());
  });

  describe('Undo flow', () => {
    const first = { ...card, tmdbId: 100, title: 'First Undo Movie' };
    const second = { ...card, tmdbId: 200, title: 'Second Undo Movie' };
    const third = { ...card, tmdbId: 300, title: 'Third Undo Movie' };
    const refill = { ...card, tmdbId: 400, title: 'Refill Undo Movie' };

    function titles() {
      return screen
        .getAllByRole('listitem')
        .map((item) => within(item).getByRole('heading', { level: 3 }).textContent);
    }

    it('waits for its PUT, consumes the notice and restores the card at its old position', async () => {
      // arrange
      const put = deferred<void>();
      const feed = serve([first, second, third]);
      let deletes = 0;
      server.use(
        http.put('*/api/recommendations/not-in-library/:tmdbId/choice', async () => {
          await put.promise;
          return noContent();
        }),
        http.delete('*/api/recommendations/not-in-library/:tmdbId/choice', () => {
          deletes += 1;
          return noContent();
        }),
      );
      renderWithQuery(<OutsideLibrarySection />);
      await screen.findByRole('region', { name: 'Not in your library yet' });

      // act
      fireEvent.click(choiceButtons(second.title).watched);
      expect(titles()).toEqual([first.title, third.title]);
      const active = notice(`Marked ${second.title} as watched · Undo`);
      fireEvent.click(active.undo);

      // assert
      expect(titles()).toEqual([first.title, second.title, third.title]);
      expect(screen.queryByRole('button', { name: 'Undo' })).not.toBeInTheDocument();
      expect(deletes).toBe(0);
      feed.replace([first, third, refill]);
      put.release();
      await waitFor(() => expect(deletes).toBe(1));
      await waitFor(() => expect(titles()).toEqual([first.title, second.title, third.title]));
      expect(screen.queryByText(refill.title)).not.toBeInTheDocument();
    });

    it('guards a late PUT-success refetch from moving or duplicating the restored card', async () => {
      // arrange
      const put = deferred<void>();
      const del = deferred<void>();
      serve([first, second, third]);
      server.use(
        http.put('*/api/recommendations/not-in-library/:tmdbId/choice', async () => {
          await put.promise;
          return noContent();
        }),
        http.delete('*/api/recommendations/not-in-library/:tmdbId/choice', async () => {
          await del.promise;
          return noContent();
        }),
      );
      renderWithQuery(<OutsideLibrarySection />);
      await screen.findByRole('region', { name: 'Not in your library yet' });
      fireEvent.click(choiceButtons(second.title).liked);
      fireEvent.click(notice(`Marked ${second.title} as liked · Undo`).undo);

      // act
      put.release();
      await waitFor(() => expect(screen.queryByText(refill.title)).not.toBeInTheDocument());
      await waitFor(() => expect(titles()).toEqual([first.title, second.title, third.title]));
      del.release();

      // assert
      await waitFor(() => expect(titles()).toEqual([first.title, second.title, third.title]));
      expect(screen.getAllByRole('heading', { name: second.title, level: 3 })).toHaveLength(1);
    });

    it('drops the refill and keeps the restored position when the DELETE refetch reorders', async () => {
      // arrange
      let deletes = 0;
      let choiceMade = false;
      server.use(
        http.get('*/api/recommendations/not-in-library', () =>
          HttpResponse.json(
            outsideResponse(
              !choiceMade
                ? [first, second, third]
                : deletes === 0
                  ? [first, third, refill]
                  : [refill, third, first, second],
            ),
          ),
        ),
        http.put('*/api/recommendations/not-in-library/:tmdbId/choice', noContent),
        http.delete('*/api/recommendations/not-in-library/:tmdbId/choice', () => {
          deletes += 1;
          return noContent();
        }),
      );
      renderWithQuery(<OutsideLibrarySection />);
      await screen.findByRole('heading', { name: second.title, level: 3 });
      choiceMade = true;
      fireEvent.click(choiceButtons(second.title).liked);
      fireEvent.click(notice(`Marked ${second.title} as liked · Undo`).undo);

      // act + assert
      await waitFor(() => expect(deletes).toBe(1));
      await waitFor(() => expect(titles()).toEqual([first.title, second.title, third.title]));
      expect(screen.queryByText(refill.title)).not.toBeInTheDocument();
    });

    it('shows the next refill after a completed Undo when a later choice refetches', async () => {
      // arrange
      const nextRefill = { ...card, tmdbId: 500, title: 'Next Refill Movie' };
      let deletes = 0;
      let phase = 0;
      server.use(
        http.get('*/api/recommendations/not-in-library', () => {
          if (phase === 0) {
            return HttpResponse.json(outsideResponse([first, second, third]));
          }
          if (phase === 1) {
            return HttpResponse.json(outsideResponse([first, third, refill]));
          }
          if (phase === 2) {
            return HttpResponse.json(outsideResponse([first, second, third]));
          }
          return HttpResponse.json(outsideResponse([first, second, nextRefill]));
        }),
        http.put('*/api/recommendations/not-in-library/:tmdbId/choice', noContent),
        http.delete('*/api/recommendations/not-in-library/:tmdbId/choice', () => {
          deletes += 1;
          return noContent();
        }),
      );
      renderWithQuery(<OutsideLibrarySection />);
      await screen.findByRole('heading', { name: second.title, level: 3 });
      phase = 1;
      fireEvent.click(choiceButtons(second.title).watched);
      await waitFor(() => expect(titles()).toEqual([first.title, third.title, refill.title]));
      phase = 2;
      fireEvent.click(notice(`Marked ${second.title} as watched · Undo`).undo);
      await waitFor(() => expect(deletes).toBe(1));
      await waitFor(() => expect(titles()).toEqual([first.title, second.title, third.title]));

      // act
      phase = 3;
      fireEvent.click(choiceButtons(third.title).liked);

      // assert
      await waitFor(() => expect(titles()).toEqual([first.title, second.title, nextRefill.title]));
      expect(screen.getByText(nextRefill.title)).toBeInTheDocument();
    });

    it('keeps the hidden state and notice when the refetch after PUT fails', async () => {
      // arrange
      const feed = serve([first]);
      server.use(http.put('*/api/recommendations/not-in-library/:tmdbId/choice', noContent));
      renderWithQuery(<OutsideLibrarySection />);
      await screen.findByRole('region', { name: 'Not in your library yet' });
      feed.replace([]);
      server.use(
        http.get('*/api/recommendations/not-in-library', () =>
          HttpResponse.json(problemDetails(503), { status: 503 }),
        ),
      );

      // act
      fireEvent.click(choiceButtons(first.title).liked);

      // assert
      await waitFor(() =>
        expect(notice(`Marked ${first.title} as liked · Undo`).container).toBeVisible(),
      );
      expect(heading()).toBeInTheDocument();
      expect(
        screen.queryByRole('heading', { name: first.title, level: 3 }),
      ).not.toBeInTheDocument();
    });

    it('keeps the restored card and drops the refill when the refetch after DELETE fails', async () => {
      // arrange
      let deletes = 0;
      let choiceMade = false;
      server.use(
        http.get('*/api/recommendations/not-in-library', () => {
          if (!choiceMade) {
            return HttpResponse.json(outsideResponse([first, second, third]));
          }
          if (deletes === 0) {
            return HttpResponse.json(outsideResponse([first, third, refill]));
          }
          return HttpResponse.json(problemDetails(503), { status: 503 });
        }),
        http.put('*/api/recommendations/not-in-library/:tmdbId/choice', noContent),
        http.delete('*/api/recommendations/not-in-library/:tmdbId/choice', () => {
          deletes += 1;
          return noContent();
        }),
      );
      renderWithQuery(<OutsideLibrarySection />);
      await screen.findByRole('heading', { name: second.title, level: 3 });
      choiceMade = true;
      fireEvent.click(choiceButtons(second.title).liked);
      fireEvent.click(notice(`Marked ${second.title} as liked · Undo`).undo);

      // act + assert
      await waitFor(() => expect(deletes).toBe(1));
      await waitFor(() => expect(titles()).toEqual([first.title, second.title, third.title]));
      expect(screen.queryByText(refill.title)).not.toBeInTheDocument();
    });

    it('re-hides the card and politely announces Undo failed when DELETE fails', async () => {
      // arrange
      serve([first, second, third]);
      server.use(
        http.put('*/api/recommendations/not-in-library/:tmdbId/choice', noContent),
        http.delete('*/api/recommendations/not-in-library/:tmdbId/choice', () =>
          HttpResponse.json(problemDetails(500), { status: 500 }),
        ),
      );
      renderWithQuery(<OutsideLibrarySection />);
      await screen.findByRole('region', { name: 'Not in your library yet' });
      fireEvent.click(choiceButtons(second.title).liked);

      // act
      fireEvent.click(notice(`Marked ${second.title} as liked · Undo`).undo);

      // assert
      await waitFor(() => {
        const announcement = screen.getByText('Undo failed');
        expect(announcement.closest('[role="status"]')).toHaveAttribute('aria-live', 'polite');
      });
      expect(
        screen.queryByRole('heading', { name: second.title, level: 3 }),
      ).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Undo' })).not.toBeInTheDocument();
    });

    it('settles an older DELETE before a newer same-ID PUT and ignores its stale failure', async () => {
      // arrange
      const put = deferred<void>();
      const del = deferred<void>();
      const events: string[] = [];
      serve([first]);
      server.use(
        http.put('*/api/recommendations/not-in-library/:tmdbId/choice', async () => {
          if (events.includes('delete')) {
            events.push('new-put');
            return noContent();
          }
          events.push('first-put');
          await put.promise;
          return noContent();
        }),
        http.delete('*/api/recommendations/not-in-library/:tmdbId/choice', async () => {
          events.push('delete');
          await del.promise;
          return HttpResponse.json(problemDetails(500), { status: 500 });
        }),
      );
      renderWithQuery(<OutsideLibrarySection />);
      await screen.findByRole('region', { name: 'Not in your library yet' });
      fireEvent.click(choiceButtons(first.title).liked);
      fireEvent.click(notice(`Marked ${first.title} as liked · Undo`).undo);
      put.release();
      await waitFor(() => expect(events).toContain('delete'));

      // act
      fireEvent.click(choiceButtons(first.title).watched);
      expect(events).not.toContain('new-put');
      del.release();

      // assert
      await waitFor(() => expect(events).toEqual(['first-put', 'delete', 'new-put']));
      expect(screen.queryByText('Undo failed')).not.toBeInTheDocument();
      expect(notice(`Marked ${first.title} as watched · Undo`).container).toBeVisible();
      expect(
        screen.queryByRole('heading', { name: first.title, level: 3 }),
      ).not.toBeInTheDocument();
    });

    it('keeps operations for other TMDb IDs independent of a pending Undo DELETE', async () => {
      // arrange
      const del = deferred<void>();
      const puts: string[] = [];
      serve([first, second]);
      server.use(
        http.put('*/api/recommendations/not-in-library/:tmdbId/choice', ({ params }) => {
          puts.push(String(params.tmdbId));
          return noContent();
        }),
        http.delete('*/api/recommendations/not-in-library/:tmdbId/choice', async () => {
          await del.promise;
          return noContent();
        }),
      );
      renderWithQuery(<OutsideLibrarySection />);
      await screen.findByRole('region', { name: 'Not in your library yet' });
      fireEvent.click(choiceButtons(first.title).liked);
      await waitFor(() => expect(notice(`Marked ${first.title} as liked · Undo`)).toBeDefined());
      fireEvent.click(notice(`Marked ${first.title} as liked · Undo`).undo);
      await waitFor(() => expect(puts).toContain(String(first.tmdbId)));

      // act
      fireEvent.click(choiceButtons(second.title).watched);

      // assert
      await waitFor(() => expect(puts).toContain(String(second.tmdbId)));
      expect(notice(`Marked ${second.title} as watched · Undo`).container).toBeVisible();
      del.release();
    });

    it('ignores a stale PUT result after Undo when a newer notice owns the row', async () => {
      // arrange
      const put = deferred<void>();
      serve([first, second]);
      server.use(
        http.put('*/api/recommendations/not-in-library/:tmdbId/choice', async ({ params }) => {
          if (params.tmdbId === String(first.tmdbId)) {
            await put.promise;
          }
          return noContent();
        }),
        http.delete('*/api/recommendations/not-in-library/:tmdbId/choice', noContent),
      );
      renderWithQuery(<OutsideLibrarySection />);
      await screen.findByRole('region', { name: 'Not in your library yet' });
      fireEvent.click(choiceButtons(first.title).liked);
      fireEvent.click(notice(`Marked ${first.title} as liked · Undo`).undo);
      fireEvent.click(choiceButtons(second.title).watched);
      await waitFor(() =>
        expect(notice(`Marked ${second.title} as watched · Undo`).container).toBeVisible(),
      );

      // act
      put.release();

      // assert
      await waitFor(() =>
        expect(titles()).toEqual(
          [first.title, second.title].filter((title) => title !== second.title),
        ),
      );
      expect(notice(`Marked ${second.title} as watched · Undo`).container).toBeVisible();
      expect(screen.queryByText(`Marked ${first.title} as liked · Undo`)).not.toBeInTheDocument();
    });
  });
});

describe('ForYouPage with discovery', () => {
  beforeEach(() => {
    __resetMovieFeedbackStore();
    __resetWatchlistStore();
  });

  it.each(['Tmdb Enabled false', 'blank Tmdb ApiKey'])(
    'keeps the library grid usable with the %s empty response',
    async () => {
      // arrange
      server.use(
        http.get('*/api/recommendations/for-you', () =>
          HttpResponse.json({
            items: [
              {
                id: 7,
                title: 'The Batman',
                posterUrl: null,
                releaseYear: 2022,
                runtime: 176,
                imdbRating: 7.8,
                enrichmentStatus: 'Enriched',
                isInWatchlist: false,
                isWatched: false,
                isNotInterested: false,
                review: 'none',
                score: 0.91,
                evidence: [],
              },
            ],
            hasMore: false,
            hasSeeds: true,
          }),
        ),
        http.get('*/api/recommendations/not-in-library', () =>
          HttpResponse.json(outsideResponse([])),
        ),
      );

      // act
      renderWithQuery(<ForYouPage />);

      // assert
      expect(await screen.findByText('The Batman')).toBeVisible();
      expect(heading()).not.toBeInTheDocument();
    },
  );

  it('shows the section below a usable library grid once discovery resolves', async () => {
    // arrange
    const gate = deferred();
    server.use(
      http.get('*/api/recommendations/for-you', () =>
        HttpResponse.json({
          items: [
            {
              id: 7,
              title: 'The Batman',
              posterUrl: null,
              releaseYear: 2022,
              runtime: 176,
              imdbRating: 7.8,
              enrichmentStatus: 'Enriched',
              isInWatchlist: false,
              isWatched: false,
              isNotInterested: false,
              review: 'none',
              score: 0.91,
              evidence: [],
            },
          ],
          hasMore: false,
          hasSeeds: true,
        }),
      ),
      http.get('*/api/recommendations/not-in-library', async () =>
        HttpResponse.json(await gate.promise),
      ),
    );

    // act
    renderWithQuery(<ForYouPage />);
    expect(await screen.findByText('The Batman')).toBeVisible();
    expect(heading()).not.toBeInTheDocument();
    gate.release(outsideResponse([card]));

    // assert
    expect(await screen.findByRole('region', { name: 'Not in your library yet' })).toBeVisible();
    expect(heading()).toBeInTheDocument();
  });
});

describe('OutsideLibrarySection batch navigation', () => {
  const first = { ...card, tmdbId: 1, title: 'Page One Pick' };
  const second = { ...card, tmdbId: 2, title: 'Page Two Pick' };
  const third = { ...card, tmdbId: 3, title: 'Page Three Pick' };

  function titles() {
    return screen
      .getAllByRole('listitem')
      .map((item) => within(item).getByRole('heading', { level: 3 }).textContent);
  }

  function nextButton() {
    return screen.getByRole('button', { name: 'Show different picks' });
  }

  function indicator() {
    return screen.queryByText(/^Batch \d+$/)?.textContent ?? null;
  }

  function servePages(
    pages: Record<number, OutsideLibraryCard[]>,
    gate?: Promise<OutsideLibraryResponse>,
  ) {
    const requests: number[] = [];
    const totalCount = Object.values(pages).reduce((sum, cards) => sum + cards.length, 0);
    server.use(
      http.get('*/api/recommendations/not-in-library', async ({ request }) => {
        const page = Number(new URL(request.url).searchParams.get('page') ?? '1');
        requests.push(page);
        if (gate !== undefined && page !== 1) {
          return HttpResponse.json(await gate);
        }
        return page in pages
          ? HttpResponse.json(outsideResponse(pages[page], page, totalCount))
          : HttpResponse.json(outsideResponse([], page, totalCount));
      }),
    );
    return requests;
  }

  it('requests the next page and shows cards and indicator from that served response', async () => {
    // arrange
    const requests = servePages({ 1: [first], 2: [second], 3: [third] });
    renderWithQuery(<OutsideLibrarySection />);
    await screen.findByRole('heading', { name: first.title, level: 3 });

    // act
    fireEvent.click(nextButton());

    // assert
    expect(await screen.findByRole('heading', { name: second.title, level: 3 })).toBeVisible();
    expect(indicator()).toBe('Batch 2');
    expect(titles()).toEqual([second.title]);
    expect(requests).toEqual([1, 2]);
  });

  it('starts every mount at page 1 and clears the indicator', async () => {
    // arrange
    const requests = servePages({ 1: [first], 2: [second] });
    const firstRender = renderWithQuery(<OutsideLibrarySection />);
    await screen.findByRole('heading', { name: first.title, level: 3 });
    fireEvent.click(nextButton());
    await screen.findByRole('heading', { name: second.title, level: 3 });

    // act
    firstRender.unmount();
    renderWithQuery(<OutsideLibrarySection />);

    // assert
    expect(await screen.findByRole('heading', { name: first.title, level: 3 })).toBeVisible();
    expect(indicator()).toBeNull();
    expect(requests).toEqual([1, 2, 1]);
  });

  it('refetches the page currently being viewed after a choice', async () => {
    // arrange
    const requests = servePages({ 1: [first], 2: [second] });
    renderWithQuery(<OutsideLibrarySection />);
    await screen.findByRole('heading', { name: first.title, level: 3 });
    fireEvent.click(nextButton());
    await screen.findByRole('heading', { name: second.title, level: 3 });
    server.use(
      http.put(
        '*/api/recommendations/not-in-library/:tmdbId/choice',
        () => new HttpResponse(null, { status: 204 }),
      ),
    );

    // act
    fireEvent.click(
      within(screen.getByRole('listitem')).getByRole('button', {
        name: `👍 Liked it ${second.title}`,
      }),
    );

    // assert
    await waitFor(() => expect(requests).toEqual([1, 2, 2]));
  });

  it('suppresses a duplicate advance while the next page is pending', async () => {
    // arrange
    const gate = deferred();
    const requests = servePages({ 1: [first], 2: [second] }, gate.promise);
    renderWithQuery(<OutsideLibrarySection />);
    await screen.findByRole('heading', { name: first.title, level: 3 });

    // act
    fireEvent.click(nextButton());
    expect(nextButton()).toBeDisabled();
    fireEvent.click(nextButton());
    gate.release(outsideResponse([second], 2));

    // assert
    expect(await screen.findByRole('heading', { name: second.title, level: 3 })).toBeVisible();
    expect(requests).toEqual([1, 2]);
    expect(nextButton()).toBeEnabled();
  });

  it('keeps the prior cards and retries the same next page after a failed advance', async () => {
    // arrange
    const requests: number[] = [];
    let failBatchTwo = true;
    server.use(
      http.get('*/api/recommendations/not-in-library', ({ request }) => {
        const page = Number(new URL(request.url).searchParams.get('page') ?? '1');
        requests.push(page);
        if (page === 1) {
          return HttpResponse.json(outsideResponse([first], 1));
        }
        if (failBatchTwo) {
          failBatchTwo = false;
          return HttpResponse.json(problemDetails(503), { status: 503 });
        }
        return HttpResponse.json(outsideResponse([second], 2));
      }),
    );
    renderWithQuery(<OutsideLibrarySection />);
    await screen.findByRole('heading', { name: first.title, level: 3 });

    // act
    fireEvent.click(nextButton());
    await waitFor(() => expect(nextButton()).toBeEnabled());

    // assert
    expect(titles()).toEqual([first.title]);
    expect(indicator()).toBeNull();
    fireEvent.click(nextButton());
    expect(await screen.findByRole('heading', { name: second.title, level: 3 })).toBeVisible();
    expect(indicator()).toBe('Batch 2');
    expect(requests).toEqual([1, 2, 2]);
  });

  it('wraps a past-end page to page 1, overwrites page 1 and requests page 2 again', async () => {
    // arrange
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    queryClient.setQueryData(outsideLibraryQueryKey(1), outsideResponse([third]));
    const requests: number[] = [];
    let pageTwoCalls = 0;
    server.use(
      http.get('*/api/recommendations/not-in-library', ({ request }) => {
        const page = Number(new URL(request.url).searchParams.get('page') ?? '1');
        requests.push(page);
        if (page === 1) {
          return HttpResponse.json(outsideResponse([first], 1, 2));
        }
        pageTwoCalls += 1;
        return HttpResponse.json(
          pageTwoCalls === 1 ? outsideResponse([], 2, 2) : outsideResponse([second], 2, 2),
        );
      }),
    );
    render(
      <QueryClientProvider client={queryClient}>
        <OutsideLibrarySection />
      </QueryClientProvider>,
    );
    await screen.findByRole('heading', { name: third.title, level: 3 });

    // act
    fireEvent.click(nextButton());

    // assert
    expect(await screen.findByRole('heading', { name: first.title, level: 3 })).toBeVisible();
    expect(indicator()).toBeNull();
    expect(requests).toEqual([2, 1]);
    expect(queryClient.getQueryData(outsideLibraryQueryKey(1))).toEqual(
      outsideResponse([first], 1, 2),
    );
    fireEvent.click(nextButton());
    expect(await screen.findByRole('heading', { name: second.title, level: 3 })).toBeVisible();
    expect(indicator()).toBe('Batch 2');
    expect(requests).toEqual([2, 1, 2]);
  });

  it('keeps the advance action for a single visible page and hides an empty served page', async () => {
    // arrange
    const requests = servePages({ 1: [first] });
    const singlePage = renderWithQuery(<OutsideLibrarySection />);
    await screen.findByRole('heading', { name: first.title, level: 3 });
    expect(nextButton()).toBeVisible();

    // act
    fireEvent.click(nextButton());

    // assert
    expect(await screen.findByRole('heading', { name: first.title, level: 3 })).toBeVisible();
    expect(indicator()).toBeNull();
    await waitFor(() => expect(requests).toEqual([1, 2, 1]));

    // act + assert
    singlePage.unmount();
    const emptyRequests = servePages({ 1: [] });
    const emptyRender = renderWithQuery(<OutsideLibrarySection />);
    await waitFor(() => expect(heading()).not.toBeInTheDocument());
    expect(emptyRender.queryByRole('button', { name: 'Show different picks' })).toBeNull();
    expect(emptyRequests).toEqual([1]);
  });

  it('ignores a late choice refetch for the previously viewed page after advancing', async () => {
    // arrange
    const late = deferred();
    let holdFirstPage = false;
    const requests: number[] = [];
    server.use(
      http.get('*/api/recommendations/not-in-library', async ({ request }) => {
        const page = Number(new URL(request.url).searchParams.get('page') ?? '1');
        requests.push(page);
        if (page === 1) {
          if (holdFirstPage) {
            return HttpResponse.json(await late.promise);
          }
          return HttpResponse.json(outsideResponse([first], 1));
        }
        return HttpResponse.json(outsideResponse([second], 2));
      }),
      http.put(
        '*/api/recommendations/not-in-library/:tmdbId/choice',
        () => new HttpResponse(null, { status: 204 }),
      ),
    );
    renderWithQuery(<OutsideLibrarySection />);
    await screen.findByRole('heading', { name: first.title, level: 3 });
    holdFirstPage = true;
    fireEvent.click(
      within(screen.getByRole('listitem')).getByRole('button', {
        name: `👍 Liked it ${first.title}`,
      }),
    );
    await waitFor(() => expect(requests.filter((page) => page === 1)).toHaveLength(2));

    // act
    fireEvent.click(nextButton());
    await screen.findByRole('heading', { name: second.title, level: 3 });
    late.release(outsideResponse([first, third], 1));

    // assert
    await waitFor(() => expect(requests).toEqual([1, 1, 2]));
    expect(titles()).toEqual([second.title]);
    expect(indicator()).toBe('Batch 2');
  });
});
