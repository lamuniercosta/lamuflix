/**
 * AUTO-GENERATED FILE — DO NOT EDIT DIRECTLY.
 *
 * Source:     src/api/openapi.json
 * Regenerate: npm run generate:api
 *
 * Any manual changes will be overwritten by the generator.
 */

import { http, HttpResponse } from 'msw';
import { success, acceptedLocation } from './fixtures';

export const handlers = [
  http.get('*/api/movies', () => HttpResponse.json(success.BrowseMovies, { status: 200 })),
  http.get('*/api/movies/:id', () => HttpResponse.json(success.GetMovieDetails, { status: 200 })),
  http.delete('*/api/movies/:id', () => new HttpResponse(null, { status: 204 })),
  http.get('*/api/movies/:id/thumbnail', () => HttpResponse.json(success.GetMovieThumbnail, { status: 200 })),
  http.get('*/api/movies/:id/stream', () => HttpResponse.json(success.StreamMovie, { status: 200 })),
  http.get('*/api/movies/:id/stream/hls/index.m3u8', () => HttpResponse.json(success.GetHlsPlaylist, { status: 200 })),
  http.get('*/api/movies/:id/stream/hls/init.mp4', () => HttpResponse.json(success.GetHlsInit, { status: 200 })),
  http.get('*/api/movies/:id/stream/hls/seg-:segment.m4s', () => HttpResponse.json(success.GetHlsSegment, { status: 200 })),
  http.get('*/api/subtitles/languages', () => HttpResponse.json(success.ListSubtitleLanguages, { status: 200 })),
  http.get('*/api/movies/:id/subtitles/search', () => HttpResponse.json(success.SearchMovieSubtitles, { status: 200 })),
  http.get('*/api/movies/:id/subtitles', () => HttpResponse.json(success.ListMovieSubtitleTracks, { status: 200 })),
  http.get('*/api/movies/:id/subtitles/:trackId/content', () => HttpResponse.json(success.GetMovieSubtitleContent, { status: 200 })),
  http.get('*/api/movies/:id/subtitles/:trackId/timing', () => HttpResponse.json(success.GetMovieSubtitleTiming, { status: 200 })),
  http.post('*/api/movies/:id/subtitles/download', () => HttpResponse.json(success.DownloadMovieSubtitle, { status: 201 })),
  http.get('*/api/movies/:id/subtitles/sidecar', () => HttpResponse.json(success.GetMovieSubtitleSidecar, { status: 200 })),
  http.post('*/api/movies/import', () => new HttpResponse(null, { status: 202, headers: { Location: acceptedLocation, 'Content-Length': '0' } })),
  http.get('*/api/movies/import/candidates', () => HttpResponse.json(success.ListImportCandidates, { status: 200 })),
  http.post('*/api/movies/import/library', () => HttpResponse.json(success.ImportLibraryFolders, { status: 200 })),
  http.post('*/api/movies/rescan', () => HttpResponse.json(success.RescanLibrary, { status: 200 })),
  http.post('*/api/movies/:id/rescan', () => HttpResponse.json(success.RescanMovie, { status: 200 })),
  http.post('*/api/movies/:id/enrichment', () => new HttpResponse(null, { status: 202, headers: { Location: acceptedLocation, 'Content-Length': '0' } })),
  http.put('*/api/movies/:id/imdb', () => new HttpResponse(null, { status: 202, headers: { Location: acceptedLocation, 'Content-Length': '0' } })),
  http.post('*/api/movies/:id/watchlist', () => new HttpResponse(null, { status: 204 })),
  http.delete('*/api/movies/:id/watchlist', () => new HttpResponse(null, { status: 204 })),
  http.post('*/api/movies/:id/play', () => new HttpResponse(null, { status: 204 })),
  http.get('*/api/playback/capabilities', () => HttpResponse.json(success.GetPlaybackCapabilities, { status: 200 })),
  http.get('*/api/genres', () => HttpResponse.json(success.GetGenres, { status: 200 })),
  http.get('*/api/folder-collections', () => HttpResponse.json(success.GetFolderCollections, { status: 200 })),
  http.get('*/api/people', () => HttpResponse.json(success.GetPeople, { status: 200 })),
  http.get('*/api/directors', () => HttpResponse.json(success.GetDirectors, { status: 200 })),
  http.post('*/api/movies/:id/watched', () => new HttpResponse(null, { status: 204 })),
  http.delete('*/api/movies/:id/watched', () => new HttpResponse(null, { status: 204 })),
  http.post('*/api/movies/:id/not-interested', () => new HttpResponse(null, { status: 204 })),
  http.delete('*/api/movies/:id/not-interested', () => new HttpResponse(null, { status: 204 })),
  http.put('*/api/movies/:id/review', () => new HttpResponse(null, { status: 204 })),
  http.get('*/api/movies/:id/recommendations', () => HttpResponse.json(success.GetRecommendations, { status: 200 })),
  http.get('*/api/recommendations/rows', () => HttpResponse.json(success.GetRecommendationRows, { status: 200 })),
  http.get('*/api/recommendations/not-in-library', () => HttpResponse.json(success.GetOutsideLibraryRecommendations, { status: 200 })),
  http.put('*/api/recommendations/not-in-library/:tmdbId/choice', () => new HttpResponse(null, { status: 204 })),
  http.delete('*/api/recommendations/not-in-library/:tmdbId/choice', () => new HttpResponse(null, { status: 204 })),
  http.get('*/api/version', () => HttpResponse.json(success.GetVersion, { status: 200 })),
  http.get('*/api/status', () => HttpResponse.json(success.GetStatus, { status: 200 })),
  http.post('*/api/status/live', () => HttpResponse.json(success.RunLiveStatusChecks, { status: 200 })),
];
