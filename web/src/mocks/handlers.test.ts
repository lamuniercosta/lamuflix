import { describe, expect, it } from 'vitest';
import { createApiClient } from '../api/client';
import { importAcceptedLocation, standingBrowseQuery } from '../test/handlers';
import {
  browseMovies,
  directors,
  genres,
  movieDetails,
  movieThumbnail,
  people,
  acceptedLocation,
  subtitleContent as subtitleContentFixture,
  subtitleTracks as subtitleTracksFixture,
} from './fixtures';

const client = createApiClient('https://test.local');

describe('generated MSW handlers', () => {
  it('answers every operation success default', async () => {
    // act
    const browse = await client.GET('/api/movies', {
      params: { query: { ...standingBrowseQuery } },
    });
    const details = await client.GET('/api/movies/{id}', { params: { path: { id: 1 } } });
    const imported = await client.POST('/api/movies/import', {
      body: { folderPath: '/media/dune' },
    });
    const enriched = await client.POST('/api/movies/{id}/enrichment', {
      params: { path: { id: 1 } },
    });
    const added = await client.POST('/api/movies/{id}/watchlist', {
      params: { path: { id: 1 } },
    });
    const removed = await client.DELETE('/api/movies/{id}/watchlist', {
      params: { path: { id: 1 } },
    });
    const played = await client.POST('/api/movies/{id}/play', { params: { path: { id: 1 } } });
    const markedWatched = await client.POST('/api/movies/{id}/watched', {
      params: { path: { id: 1 } },
    });
    const unmarkedWatched = await client.DELETE('/api/movies/{id}/watched', {
      params: { path: { id: 1 } },
    });
    const markedNotInterested = await client.POST('/api/movies/{id}/not-interested', {
      params: { path: { id: 1 } },
    });
    const unmarkedNotInterested = await client.DELETE('/api/movies/{id}/not-interested', {
      params: { path: { id: 1 } },
    });
    const genreList = await client.GET('/api/genres');
    const peopleList = await client.GET('/api/people', { params: { query: { role: 'actor' } } });
    const directorList = await client.GET('/api/directors');
    const thumbnail = await client.GET('/api/movies/{id}/thumbnail', {
      params: { path: { id: 1 } },
    });
    const subtitleTracks = await client.GET('/api/movies/{id}/subtitles', {
      params: { path: { id: 1 } },
    });
    const subtitleContent = await client.GET('/api/movies/{id}/subtitles/{trackId}/content', {
      params: { path: { id: 1, trackId: 'f8a2c1' } },
    });

    // assert
    expect(browse.data).toEqual(browseMovies);
    expect(details.data).toEqual(movieDetails);
    expect(imported.response.status).toBe(202);
    expect(imported.response.headers.get('location')).toBe(importAcceptedLocation);
    expect(enriched.response.status).toBe(202);
    expect(enriched.response.headers.get('location')).toBe(acceptedLocation);
    expect(added.response.status).toBe(204);
    expect(removed.response.status).toBe(204);
    expect(played.response.status).toBe(204);
    expect(markedWatched.response.status).toBe(204);
    expect(unmarkedWatched.response.status).toBe(204);
    expect(markedNotInterested.response.status).toBe(204);
    expect(unmarkedNotInterested.response.status).toBe(204);
    expect(genreList.data).toEqual(genres);
    expect(peopleList.data).toEqual(people);
    expect(directorList.data).toEqual(directors);
    expect(thumbnail.data).toEqual(movieThumbnail);
    expect(subtitleTracks.data).toEqual(subtitleTracksFixture);
    expect(subtitleContent.data).toEqual(subtitleContentFixture);
  });

  it('restores the success defaults after an override resets', async () => {
    // act
    const browse = await client.GET('/api/movies', {
      params: { query: { ...standingBrowseQuery } },
    });
    const details = await client.GET('/api/movies/{id}', { params: { path: { id: 1 } } });

    // assert
    expect(browse.data).toEqual(browseMovies);
    expect(details.data).toEqual(movieDetails);
    expect(browseMovies.items).toHaveLength(2);
  });

  it('fails an unhandled /api request without reaching the real network', async () => {
    // act
    const error = await fetch('https://test.local/api/does-not-exist').then(
      () => null,
      (reason: unknown) => reason,
    );

    // assert
    expect(error).toBeInstanceOf(Error);
    expect(String(error)).not.toContain('ENOTFOUND');
  });
});
