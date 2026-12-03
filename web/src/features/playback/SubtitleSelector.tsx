import { useId, useRef, type KeyboardEvent as ReactKeyboardEvent } from 'react';
import {
  SUBTITLES_EMPTY_COPY,
  SUBTITLES_LOADING_COPY,
  SUBTITLES_OFF_COPY,
  SUBTITLES_RETRY_COPY,
  SUBTITLES_UNAVAILABLE_COPY,
  subtitleSelectLabel,
  subtitlesRetryLabel,
} from './subtitleCopy';
import type {
  SubtitleContentStatus,
  SubtitleListStatus,
  SubtitleTrack,
} from './useSubtitlePlayback';

export interface SubtitleSelectorProps {
  title: string;
  listStatus: SubtitleListStatus;
  contentStatus: SubtitleContentStatus;
  tracks: readonly SubtitleTrack[];
  selectedId: string | null;
  onSelect: (trackId: string | null) => void;
  onRetryList: () => void;
}

interface TrackChoice {
  id: string | null;
  label: string;
}

interface LanguageGroup {
  language: string;
  tracks: SubtitleTrack[];
}

const OFF_CHOICE: TrackChoice = { id: null, label: SUBTITLES_OFF_COPY };

function displayLabel(track: SubtitleTrack): string {
  const { provider, releaseName } = track;
  return provider?.trim() && releaseName?.trim() ? `${releaseName} · ${provider}` : track.label;
}

function groupByLanguage(tracks: readonly SubtitleTrack[]): LanguageGroup[] {
  const groups: LanguageGroup[] = [];
  const byLanguage = new Map<string, LanguageGroup>();
  for (const track of tracks) {
    let group = byLanguage.get(track.language);
    if (!group) {
      group = { language: track.language, tracks: [] };
      byLanguage.set(track.language, group);
      groups.push(group);
    }
    group.tracks.push(track);
  }
  return groups;
}

export default function SubtitleSelector({
  title,
  listStatus,
  contentStatus,
  tracks,
  selectedId,
  onSelect,
  onRetryList,
}: SubtitleSelectorProps) {
  const groupRef = useRef<HTMLDivElement | null>(null);
  const headingId = useId();

  if (listStatus === 'error') {
    return (
      <div className="subtitle-selector">
        <p className="subtitle-selector-status" role="status">
          {SUBTITLES_UNAVAILABLE_COPY}
        </p>
        <button
          type="button"
          className="lamu-action-quiet"
          aria-label={subtitlesRetryLabel(title)}
          onClick={onRetryList}
        >
          {SUBTITLES_RETRY_COPY}
        </button>
      </div>
    );
  }

  if (listStatus === 'loading') {
    return (
      <div className="subtitle-selector" aria-busy="true">
        <p className="subtitle-selector-status" role="status">
          {SUBTITLES_LOADING_COPY}
        </p>
      </div>
    );
  }

  if (tracks.length === 0) {
    return (
      <div className="subtitle-selector">
        <p className="subtitle-selector-status" role="status">
          {contentStatus === 'error' ? SUBTITLES_UNAVAILABLE_COPY : SUBTITLES_EMPTY_COPY}
        </p>
      </div>
    );
  }

  const languageGroups = groupByLanguage(tracks);
  const choices: TrackChoice[] = [
    OFF_CHOICE,
    ...languageGroups.flatMap((group) =>
      group.tracks.map((track) => ({ id: track.id, label: displayLabel(track) })),
    ),
  ];
  const choiceIndexById = new Map(choices.slice(1).map((choice, index) => [choice.id, index + 1]));
  const activeIndex = Math.max(
    0,
    choices.findIndex((choice) => choice.id === selectedId),
  );

  const focusChoice = (index: number) => {
    const next = groupRef.current?.querySelectorAll<HTMLElement>('[role="radio"]')[index];
    next?.focus();
  };

  const selectAndFocus = (index: number) => {
    onSelect(choices[index].id);
    focusChoice(index);
  };

  const move = (index: number, delta: number) => {
    selectAndFocus((index + delta + choices.length) % choices.length);
  };

  const handleMoveKey = (event: ReactKeyboardEvent<HTMLButtonElement>, index: number): boolean => {
    switch (event.key) {
      case 'ArrowDown':
      case 'ArrowRight':
        move(index, 1);
        return true;
      case 'ArrowUp':
      case 'ArrowLeft':
        move(index, -1);
        return true;
      default:
        return false;
    }
  };

  const handleJumpKey = (event: ReactKeyboardEvent<HTMLButtonElement>): boolean => {
    switch (event.key) {
      case 'Home':
        selectAndFocus(0);
        return true;
      case 'End':
        selectAndFocus(choices.length - 1);
        return true;
      default:
        return false;
    }
  };

  const handleKeyDown = (event: ReactKeyboardEvent<HTMLButtonElement>, index: number) => {
    if (handleMoveKey(event, index)) {
      event.preventDefault();
      event.stopPropagation();
      return;
    }
    if (handleJumpKey(event)) {
      event.preventDefault();
      event.stopPropagation();
      return;
    }
    if (event.key !== ' ' && event.key !== 'Enter') return;
    event.preventDefault();
    event.stopPropagation();
    onSelect(choices[index].id);
  };

  const renderChoice = (choice: TrackChoice, index: number) => {
    const checked = choice.id === selectedId || (index === 0 && selectedId === null);
    return (
      <button
        key={choice.id ?? 'off'}
        type="button"
        role="radio"
        aria-checked={checked}
        aria-label={choice.label}
        data-track-id={choice.id ?? ''}
        tabIndex={index === activeIndex ? 0 : -1}
        className="subtitle-selector-option"
        onClick={() => onSelect(choice.id)}
        onKeyDown={(event) => handleKeyDown(event, index)}
      >
        <span className="subtitle-selector-check" aria-hidden="true">
          {checked ? '✓' : ''}
        </span>
        <span className="subtitle-selector-option-label">{choice.label}</span>
      </button>
    );
  };

  return (
    <div className="subtitle-selector">
      <div
        ref={groupRef}
        className="subtitle-selector-list"
        role="radiogroup"
        aria-label={subtitleSelectLabel(title)}
      >
        {renderChoice(OFF_CHOICE, 0)}
        {languageGroups.map((group, groupIndex) => (
          <div
            key={group.language}
            role="group"
            aria-labelledby={`${headingId}-${groupIndex}`}
            className="subtitle-selector-language"
          >
            <h3 id={`${headingId}-${groupIndex}`} className="subtitle-selector-language-heading">
              {group.language}
            </h3>
            {group.tracks.map((track) => {
              const index = choiceIndexById.get(track.id) ?? 0;
              return renderChoice({ id: track.id, label: displayLabel(track) }, index);
            })}
          </div>
        ))}
      </div>
      {contentStatus === 'error' ? (
        <p className="subtitle-selector-status" role="status">
          {SUBTITLES_UNAVAILABLE_COPY}
        </p>
      ) : null}
    </div>
  );
}
