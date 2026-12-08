import { useEffect, useState, type Ref } from 'react';
import { client } from '../../api/client';
import { subtitleSelectLabel } from './subtitleCopy';
import SubtitleSelector from './SubtitleSelector';
import type { SubtitlePlayback, SubtitleTrack } from './useSubtitlePlayback';
import './SubtitlesTab.css';

/** Shared with the Find subtitles dialog (DEV-593 FR-010 title lead). */
export const FIND_SUBTITLES_COPY = 'Find subtitles';
/** Closed dismissal copy for the dialog; the ticket fixes no wording for this label. */
export const FIND_SUBTITLES_CLOSE_LABEL = 'Close find subtitles';
/** Shared with the Find subtitles dialog (DEV-593 FR-006, brief Q5 copy decision). */
export const SUBTITLE_FIND_MORE_COPY = 'Find more subtitles';
/** Shared with the Find subtitles dialog (DEV-593 brief Q5 no-tracks copy decision). */
export const SUBTITLE_NO_TRACKS_COPY = 'This movie has no subtitles yet.';

export interface SubtitlesTabProps {
  title: string;
  movieId: number;
  playback: SubtitlePlayback;
  /** FR-009: opens the Find subtitles popup. */
  onFindMore?: () => void;
  /** FR-011: the dismiss path returns focus here. */
  findMoreRef?: Ref<HTMLButtonElement>;
}

/**
 * Display-only language-name lookup for the installed-track headings.
 *
 * FR-004 requires the full language name that the Find subtitles dialog also uses, and the
 * dialog reads it from the existing generated language catalog. This lookup never searches,
 * never reports a failure and never blocks the list: an unavailable catalog keeps raw codes.
 */
function useLanguageNames(movieId: number | string): ReadonlyMap<string, string> {
  const [names, setNames] = useState<ReadonlyMap<string, string>>(() => new Map());

  useEffect(() => {
    let cancelled = false;
    void (async () => {
      let next: ReadonlyMap<string, string> = new Map();
      try {
        const result = await client.GET('/api/subtitles/languages');
        if (result.error === undefined && result.data) {
          next = new Map(
            result.data.languages.map((language) => [language.code, language.englishName]),
          );
        }
      } catch {
        // Display-only lookup: an unreachable catalog keeps the raw language codes.
      }
      if (!cancelled) setNames(next);
    })();
    return () => {
      cancelled = true;
    };
  }, [movieId]);

  return names;
}

/**
 * SubtitleSelector groups tracks by `language` and prints that value in the group heading, so
 * the tab hands it display-ready groups: the DEV-553 order and ids stay untouched while each
 * group heading becomes the full language name. A name shared by two codes keeps both groups
 * distinct by falling back to `name (code)`.
 */
function withLanguageHeadings(
  tracks: readonly SubtitleTrack[],
  names: ReadonlyMap<string, string>,
): SubtitleTrack[] {
  const codes = Array.from(new Set(tracks.map((track) => track.language)));
  const nameCounts = new Map<string, number>();
  for (const code of codes) {
    const name = names.get(code) ?? code;
    nameCounts.set(name, (nameCounts.get(name) ?? 0) + 1);
  }
  const headings = new Map<string, string>();
  for (const code of codes) {
    const name = names.get(code) ?? code;
    headings.set(code, (nameCounts.get(name) ?? 0) > 1 ? `${name} (${code})` : name);
  }
  return tracks.map((track) => ({
    ...track,
    language: headings.get(track.language) ?? track.language,
  }));
}

export default function SubtitlesTab({
  title,
  movieId,
  playback,
  onFindMore,
  findMoreRef,
}: SubtitlesTabProps) {
  const languageNames = useLanguageNames(movieId);
  const tracks = withLanguageHeadings(playback.tracks, languageNames);
  const noTracks = playback.listStatus === 'ready' && tracks.length === 0;

  return (
    <section className="subtitles-tab" aria-label={subtitleSelectLabel(title)}>
      <div className="subtitles-tab-tracks">
        {noTracks ? (
          <p className="subtitles-tab-status" role="status">
            {SUBTITLE_NO_TRACKS_COPY}
          </p>
        ) : (
          <SubtitleSelector
            title={title}
            listStatus={playback.listStatus}
            contentStatus={playback.contentStatus}
            tracks={tracks}
            selectedId={playback.selection?.trackId ?? null}
            onSelect={playback.select}
            onRetryList={playback.retryList}
          />
        )}
      </div>
      <button
        ref={findMoreRef}
        type="button"
        className="lamu-action-quiet subtitles-tab-find-more"
        onClick={onFindMore}
      >
        {SUBTITLE_FIND_MORE_COPY}
      </button>
    </section>
  );
}
