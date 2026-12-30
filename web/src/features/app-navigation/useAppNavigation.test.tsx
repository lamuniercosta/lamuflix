import { act, renderHook } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import {
  currentReturnUrl,
  openMovie,
  openMoviePlayer,
  parseMovieId,
  readPlayerIntent,
  readReturnUrl,
  useAppNavigation,
  validateLibraryReturnUrl,
} from './useAppNavigation';

describe('parseMovieId', () => {
  it.each([
    ['/'],
    ['/movies/0'],
    ['/movies/-3'],
    ['/movies/abc'],
    ['/movies/1.5'],
    ['/movies/9007199254740993'],
    ['/other'],
  ])('falls back to the library for %s', (path) => {
    expect(parseMovieId(path)).toBeNull();
  });
});

describe('validateLibraryReturnUrl', () => {
  it('accepts an exact same-origin library path and query', () => {
    window.history.replaceState({}, '', '/');
    expect(validateLibraryReturnUrl('/?text=dune&page=2')).toBe('/?text=dune&page=2');
  });

  it.each([[null], [undefined], [''], ['not a url %%'], ['https://example.com/?text=x']])(
    'rejects %s',
    (value) => {
      window.history.replaceState({}, '', '/');
      expect(validateLibraryReturnUrl(value)).toBeNull();
    },
  );

  it('rejects a same-origin non-library path', () => {
    window.history.replaceState({}, '', '/');
    expect(validateLibraryReturnUrl('/movies/1?text=x')).toBeNull();
  });
});

describe('readReturnUrl', () => {
  it.each([[null], [undefined], [{}], [{ libraryReturnUrl: '/movies/1' }]])(
    'returns null for %s',
    (state) => {
      expect(readReturnUrl(state)).toBeNull();
    },
  );
});

describe('useAppNavigation', () => {
  it('publishes app-initiated navigation and subscribes to popstate', () => {
    window.history.replaceState({}, '', '/');
    const { result } = renderHook(() => useAppNavigation());

    expect(result.current.route.pathname).toBe('/');

    act(() => {
      result.current.navigate('/movies/3', { state: { libraryReturnUrl: '/?text=x' } });
    });
    expect(result.current.route.pathname).toBe('/movies/3');
    expect(currentReturnUrl()).toBe('/?text=x');

    act(() => {
      window.history.replaceState({}, '', '/?text=y');
      window.dispatchEvent(new PopStateEvent('popstate'));
    });
    expect(result.current.route.pathname).toBe('/');
    expect(result.current.route.search).toBe('?text=y');
  });

  it('replaces rather than pushes when navigating to the current URL', () => {
    window.history.replaceState({}, '', '/?text=dune');
    const { result } = renderHook(() => useAppNavigation());
    const before = window.history.length;

    act(() => {
      result.current.navigate('/?text=dune', { state: { libraryReturnUrl: '/?text=dune' } });
    });

    expect(window.history.length).toBe(before);
    expect(currentReturnUrl()).toBe('/?text=dune');
  });

  it('resyncs on popstate even when only history state changed', () => {
    window.history.replaceState({ libraryReturnUrl: '/?text=a' }, '', '/movies/1');
    const { result } = renderHook(() => useAppNavigation());
    const before = result.current.route.routeKey;

    act(() => {
      window.history.replaceState({ libraryReturnUrl: '/?text=b' }, '', '/movies/1');
      window.dispatchEvent(new PopStateEvent('popstate'));
    });

    expect(result.current.route.routeKey).toBeGreaterThan(before);
    expect(currentReturnUrl()).toBe('/?text=b');
  });

  it('applies exactly one route update per programmatic navigation', () => {
    window.history.replaceState({}, '', '/');
    const { result } = renderHook(() => useAppNavigation());

    const before = result.current.route.routeKey;
    act(() => {
      result.current.navigate('/?text=once');
    });

    expect(result.current.route.routeKey).toBe(before + 1);
  });

  it('returns false for a malformed navigation target instead of throwing', () => {
    window.history.replaceState({}, '', '/');
    const { result } = renderHook(() => useAppNavigation());

    let navigated: boolean | undefined;
    expect(() => {
      act(() => {
        navigated = result.current.navigate('http://[');
      });
    }).not.toThrow();
    expect(navigated).toBe(false);
    expect(window.location.pathname).toBe('/');
  });

  it('resyncs from the shared notification without a synthetic popstate', () => {
    window.history.replaceState({}, '', '/?text=dune');
    const { result } = renderHook(() => useAppNavigation());
    const before = result.current.route.routeKey;
    const dispatch = vi.spyOn(window, 'dispatchEvent');

    act(() => {
      openMovie(7, { playerIntent: true });
    });

    const popstateDispatches = dispatch.mock.calls.filter(
      ([event]) => event instanceof PopStateEvent,
    );
    expect(popstateDispatches).toHaveLength(0);
    expect(result.current.route.pathname).toBe('/movies/7');
    expect(result.current.route.routeKey).toBe(before + 1);
    expect(readPlayerIntent(window.history.state)).toBe(true);
    expect(currentReturnUrl()).toBe('/?text=dune');

    dispatch.mockRestore();
  });

  it('stops applying programmatic navigation after unmount', () => {
    window.history.replaceState({}, '', '/');
    const { result, unmount } = renderHook(() => useAppNavigation());
    const lastKey = result.current.route.routeKey;

    unmount();
    act(() => {
      openMoviePlayer(4);
    });

    expect(result.current.route.routeKey).toBe(lastKey);
  });
});

describe('readPlayerIntent', () => {
  it('accepts only an explicit true playerIntent flag', () => {
    expect(readPlayerIntent({ playerIntent: true })).toBe(true);
  });

  it.each([[null], [undefined], [{}], [{ playerIntent: false }], [{ playerIntent: 'true' }]])(
    'rejects %s',
    (state) => {
      expect(readPlayerIntent(state)).toBe(false);
    },
  );
});

describe('openMoviePlayer', () => {
  it('navigates to the movie details and marks player intent without posting play', () => {
    window.history.replaceState(null, '', '/?text=dune');

    openMoviePlayer(7);

    expect(window.location.pathname).toBe('/movies/7');
    expect(readPlayerIntent(window.history.state)).toBe(true);
    expect(currentReturnUrl()).toBe('/?text=dune');
  });

  it('keeps the active library query as the return URL', () => {
    window.history.replaceState(null, '', '/?statuses=Pending');

    openMoviePlayer(3);

    expect(window.location.pathname).toBe('/movies/3');
    expect(window.history.state).toEqual({
      libraryReturnUrl: '/?statuses=Pending',
      playerIntent: true,
    });
  });
});
