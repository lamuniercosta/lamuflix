import {
  useCallback,
  useEffect,
  useId,
  useRef,
  useState,
  type KeyboardEvent as ReactKeyboardEvent,
  type MouseEvent as ReactMouseEvent,
} from 'react';
import {
  MediaController,
  MediaControlBar,
  MediaFullscreenButton,
  MediaLoadingIndicator,
  MediaMuteButton,
  MediaPlayButton,
  MediaTimeDisplay,
  MediaTimeRange,
  MediaVolumeRange,
} from 'media-chrome/react';
import {
  AUTOPLAY_BLOCKED_COPY,
  ENDED_ANNOUNCEMENT,
  ERROR_COPY,
  LOADING_COPY,
  OPEN_LOCAL_COPY,
  PLAYBACK_RATE_OPTIONS,
  PREPARING_COPY,
  RETRY_COPY,
  SETTINGS_LABEL,
  SPEED_LABEL,
  VOLUME_BOOST_LABEL,
  openLocalLabel,
  playbackRateLabel,
  playerRegionLabel,
  retryLabel,
} from './playerCopy';
import { SUBTITLES_LABEL, SUBTITLES_TRIGGER_COPY } from './subtitleCopy';
import CaptionOverlay from './CaptionOverlay';
import FindSubtitlesDialog from './FindSubtitlesDialog';
import SubtitlePanel, { type SubtitlePanelTab } from './SubtitlePanel';
import { applySubtitleTrackModes, watchSubtitleTrackModes } from './subtitleTrackModes';
import type { SubtitleDelayDirection } from './subtitleTiming';
import { useBrowserPlayer, type MediaDiagnostic } from './useBrowserPlayer';
import { useSubtitleCues, type SubtitleCueList } from './useSubtitleCues';
import { useSubtitleOptions } from './useSubtitleOptions';
import { useSubtitlePlayback } from './useSubtitlePlayback';
import { useSubtitleTiming } from './useSubtitleTiming';
import { useSubtitleAcquisition } from './useSubtitleAcquisition';
import type { SubtitleStorage } from './subtitlePreferences';
import './BrowserPlayer.css';

const SEEK_STEP_SECONDS = 10;
export const CLICK_ARBITRATION_MS = 250;
const NARROW_VOLUME_SLIDER_PX = 480;
const NARROW_DURATION_PX = 384;
const NON_INTERACTIVE_SELECTOR =
  'input, textarea, select, [contenteditable]:not([contenteditable="false"]), [role="dialog"]';
const FOCUSABLE_SELECTOR =
  'button, [href], input, select, textarea, [tabindex]:not([tabindex="-1"])';
const SLIDER_SELECTOR = 'media-volume-range, media-time-range, input[type="range"]';
const OFF_PERCENT = 100;

interface CcSurface {
  movieId: number | string;
  open: boolean;
  tab: SubtitlePanelTab;
}

interface SettingsSurface {
  movieId: number | string;
  open: boolean;
  section: 'root' | 'speed' | 'boost';
}

function freshSurface(movieId: number | string): CcSurface {
  return { movieId, open: false, tab: 'subtitles' };
}

function freshSettings(movieId: number | string): SettingsSurface {
  return { movieId, open: false, section: 'root' };
}

function boostOptionLabel(percent: number): string {
  return percent === OFF_PERCENT ? 'Off (100%)' : `${percent}%`;
}

function boostValueLabel(percent: number): string {
  return percent === OFF_PERCENT ? 'Off' : `${percent}%`;
}

export interface BrowserPlayerProps {
  title: string;
  movieId: number | string;
  streamUrl: string;
  /** Movie release year for the FR-010 Find subtitles title, from the player movie context. */
  year?: number | string | null;
  localPlayEnabled?: boolean;
  onOpenLocal?: () => void;
  onDiagnostic?: (diagnostic: MediaDiagnostic) => void;
}

function isExcludedTarget(target: EventTarget | null): boolean {
  return target instanceof HTMLElement && target.closest(NON_INTERACTIVE_SELECTOR) !== null;
}

function isPlayerOwned(target: EventTarget | null, container: HTMLElement | null): boolean {
  return target instanceof Node && container !== null && container.contains(target);
}

const SPACE_OWNING_SELECTOR =
  'button, [role="button"], [role="radio"], [role="tab"], [role="menuitem"], ' +
  '[role="menuitemradio"], [role="menuitemcheckbox"]';

function ownsSpaceActivation(target: EventTarget | null): boolean {
  return target instanceof HTMLElement && target.closest(SPACE_OWNING_SELECTOR) !== null;
}

function isContainedInAny(node: unknown, elements: readonly (Node | null)[]): boolean {
  if (!(node instanceof Node)) return false;
  return elements.some((element) => element !== null && element.contains(node));
}

function focusableWithin(root: HTMLElement | null): HTMLElement[] {
  if (!root) return [];
  return Array.from(root.querySelectorAll<HTMLElement>(FOCUSABLE_SELECTOR)).filter(
    (element) => !element.hasAttribute('disabled'),
  );
}

function focusFirstWithin(root: HTMLElement | null): void {
  focusableWithin(root)[0]?.focus();
}

function focusElement(element: HTMLElement | null): void {
  if (!element) return;
  const inner = element.shadowRoot?.querySelector<HTMLElement>('button, input');
  (inner ?? element).focus();
}

function settingsHeaderLabel(section: SettingsSurface['section']): string {
  if (section === 'speed') return SPEED_LABEL;
  if (section === 'boost') return VOLUME_BOOST_LABEL;
  return SETTINGS_LABEL;
}

interface MenuRadioItem {
  key: number;
  label: string;
  checked: boolean;
  boostOption?: number;
}

function MenuRadioList({
  items,
  onSelect,
}: {
  items: readonly MenuRadioItem[];
  onSelect: (key: number) => void;
}) {
  return items.map((item) => (
    <button
      key={item.key}
      type="button"
      role="menuitemradio"
      aria-checked={item.checked}
      {...(item.boostOption === undefined ? {} : { 'data-boost-option': item.boostOption })}
      className="browser-player-menu-item"
      onClick={() => onSelect(item.key)}
    >
      <span className="browser-player-menu-check" aria-hidden="true" />
      <span className="browser-player-menu-label">{item.label}</span>
    </button>
  ));
}

function exitFullscreenIfActive(): boolean {
  if (!document.fullscreenElement) return false;
  void document.exitFullscreen?.().catch(() => {});
  return true;
}

function enterFullscreen(element: HTMLElement | null): void {
  void element?.requestFullscreen?.().catch(() => {});
}

const DEFAULT_SURFACE_WIDTH_PX = 640;
/** ~36rem at the 16px root font size: below this the CC panel fills the player width. */
const NARROW_PLAYER_WIDTH_PX = 36 * 16;

function readLocalStorage(): SubtitleStorage | null {
  try {
    return window.localStorage;
  } catch {
    return null;
  }
}

function GearIcon() {
  return (
    <svg aria-hidden="true" viewBox="0 0 24 24" width="20" height="20" focusable="false">
      <path
        fill="currentColor"
        d="M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8Zm0 6a2 2 0 1 1 0-4 2 2 0 0 1 0 4Zm8.4-1.6.9-1.5-1.9-1.1a6.9 6.9 0 0 0-.7-1.7l.4-2.1-1.7-1-1.5 1.5a7 7 0 0 0-1.8-.4L12.8 2h-2l-.3 2.1a7 7 0 0 0-1.8.4L7.2 3 5.5 4l.4 2.1a6.9 6.9 0 0 0-.7 1.7L3.2 8.9l.9 1.5-.9 1.6 1.9 1.1c.2.6.4 1.2.7 1.7L5.5 17l1.7 1 1.5-1.5c.6.2 1.2.4 1.8.4l.3 2.1h2l.3-2.1c.6 0 1.2-.2 1.8-.4l1.5 1.5 1.7-1-.4-2.1c.3-.5.5-1.1.7-1.7l1.9-1.1-.9-1.6Z"
      />
    </svg>
  );
}

export default function BrowserPlayer({
  title,
  movieId,
  streamUrl,
  year,
  localPlayEnabled = false,
  onOpenLocal,
  onDiagnostic,
}: BrowserPlayerProps) {
  const {
    status,
    videoRef,
    elementKey,
    boostSupported,
    boostPercent,
    boostOptions,
    setBoost,
    retry,
    togglePlay,
    seekBy,
    toggleMute,
  } = useBrowserPlayer({ streamUrl, movieId, onDiagnostic });
  const regionRef = useRef<HTMLElement | null>(null);
  const frameRef = useRef<HTMLDivElement | null>(null);
  const chromeRef = useRef<HTMLElement | null>(null);
  const ccTriggerRef = useRef<HTMLButtonElement | null>(null);
  const gearTriggerRef = useRef<HTMLButtonElement | null>(null);
  const menuRef = useRef<HTMLDivElement | null>(null);
  const muteButtonRef = useRef<HTMLElement | null>(null);
  const volumeRangeRef = useRef<HTMLElement | null>(null);
  const findMoreRef = useRef<HTMLButtonElement | null>(null);
  const panelId = useId();
  const menuId = useId();
  const [ccSurface, setCcSurface] = useState<CcSurface>(() => freshSurface(movieId));
  const [findDialog, setFindDialog] = useState<{ movieId: number | string; open: boolean }>(() => ({
    movieId,
    open: false,
  }));
  /** Synchronous mirror of `findOpen` so the two dismissal paths cannot both run. */
  const findOpenRef = useRef(false);
  const surface = ccSurface.movieId === movieId ? ccSurface : freshSurface(movieId);
  const ccOpen = surface.open;
  const ccTab = surface.tab;
  const [settingsState, setSettingsState] = useState<SettingsSurface>(() => freshSettings(movieId));
  const settings = settingsState.movieId === movieId ? settingsState : freshSettings(movieId);
  const settingsOpen = settings.open;
  const settingsSection = settings.section;
  const [liveRate, setLiveRate] = useState(1);
  const subtitles = useSubtitlePlayback(movieId);
  /**
   * DEV-593 FR-014/FR-026: search is dialog-scoped and detaches on dismissal, while a submitted
   * batch stays at this movie boundary. Both live in the existing acquisition seam.
   */
  const findOpen = findDialog.movieId === movieId && findDialog.open;
  const acquisition = useSubtitleAcquisition(movieId, { active: findOpen });
  const { selection, contentStatus, tracks } = subtitles;
  const showTrack = selection !== null && contentStatus === 'ready';
  const selectionTrackId = selection?.trackId ?? null;
  const timing = useSubtitleTiming({
    movieId,
    trackId: showTrack ? selectionTrackId : null,
  });
  const options = useSubtitleOptions({
    movieId,
    trackId: selectionTrackId,
    storage: readLocalStorage,
    automaticDelayMs: timing.automaticDelayMs,
  });
  const timingEnabled = showTrack;
  const [mediaElement, setMediaElement] = useState<HTMLVideoElement | null>(null);
  const [surfaceWidthPx, setSurfaceWidthPx] = useState(DEFAULT_SURFACE_WIDTH_PX);
  const [isFullscreen, setIsFullscreen] = useState(false);

  const desiredTrackId = showTrack ? (selection?.trackId ?? null) : null;

  const [activeCueList, setActiveCueList] = useState<SubtitleCueList | null>(null);
  const trackRef = useCallback(
    (element: HTMLTrackElement | null) => {
      if (!element || element.dataset.trackId !== desiredTrackId) return;
      const track = element.track as unknown as SubtitleCueList | null | undefined;
      setActiveCueList(track && typeof track.addEventListener === 'function' ? track : null);
    },
    [desiredTrackId],
  );

  const activeCues = useSubtitleCues({
    media: mediaElement,
    cueList: desiredTrackId === null ? null : activeCueList,
    hasTrack: timingEnabled,
    delayMs: options.delayMs,
  });
  const focusInsideSurfaceRef = useRef(false);
  const previousMovieRef = useRef(movieId);
  const ccOpenRef = useRef(ccOpen);
  const menuOpenRef = useRef(settingsOpen);
  const pendingClickRef = useRef<number | null>(null);
  // FR-011: last observed native fullscreen state for the shared `fullscreenchange` exit path.
  const lastFullscreenRef = useRef<boolean | null>(null);

  useEffect(() => {
    ccOpenRef.current = ccOpen;
    menuOpenRef.current = settingsOpen;
    findOpenRef.current = findOpen;
  }, [ccOpen, settingsOpen, findOpen]);

  const keyboardModalityRef = useRef(false);

  useEffect(() => {
    const onKeyDown = () => {
      keyboardModalityRef.current = true;
    };
    const onPointerDown = () => {
      keyboardModalityRef.current = false;
    };
    document.addEventListener('keydown', onKeyDown, true);
    document.addEventListener('pointerdown', onPointerDown, true);
    return () => {
      document.removeEventListener('keydown', onKeyDown, true);
      document.removeEventListener('pointerdown', onPointerDown, true);
    };
  }, []);

  const isKeyboardModality = useCallback(() => {
    if (keyboardModalityRef.current) return true;
    return chromeRef.current?.hasAttribute('keyboardcontrol') ?? false;
  }, []);

  const cancelPendingClick = useCallback(() => {
    if (pendingClickRef.current === null) return;
    window.clearTimeout(pendingClickRef.current);
    pendingClickRef.current = null;
  }, []);

  useEffect(() => cancelPendingClick, [cancelPendingClick, movieId, streamUrl]);

  useEffect(() => {
    const previous = previousMovieRef.current;
    previousMovieRef.current = movieId;
    if (previous !== movieId) {
      if (focusInsideSurfaceRef.current) regionRef.current?.focus();
      focusInsideSurfaceRef.current = false;
      return;
    }
    regionRef.current?.focus();
  }, [movieId]);

  useEffect(() => {
    const frame = frameRef.current;
    if (!frame || document.fullscreenElement) return;
    const viewportHeight = window.innerHeight || document.documentElement.clientHeight || 0;
    if (viewportHeight <= 0) return;
    const rect = frame.getBoundingClientRect();
    if (rect.top >= 0 && rect.bottom <= viewportHeight) return;
    frame.scrollIntoView?.({ block: 'nearest', behavior: 'auto' });
  }, []);

  useEffect(() => {
    const onFocusIn = (event: Event) => {
      const target = event.target;
      const panel = document.getElementById(panelId);
      focusInsideSurfaceRef.current = isContainedInAny(target, [panel, menuRef.current]);
      const controller = chromeRef.current;
      if (
        controller?.hasAttribute('userinactive') &&
        isKeyboardModality() &&
        isPlayerOwned(target, controller)
      ) {
        controller.removeAttribute('userinactive');
      }
    };
    document.addEventListener('focusin', onFocusIn);
    return () => document.removeEventListener('focusin', onFocusIn);
  }, [isKeyboardModality, panelId]);

  useEffect(() => {
    const controller = chromeRef.current;
    if (!controller) return;
    const observer = new MutationObserver(() => {
      if (!controller.hasAttribute('userinactive')) return;
      if (!isKeyboardModality()) return;
      if (!isPlayerOwned(document.activeElement, controller)) return;
      controller.removeAttribute('userinactive');
    });
    observer.observe(controller, { attributes: true, attributeFilter: ['userinactive'] });
    return () => observer.disconnect();
  }, [isKeyboardModality]);

  useEffect(() => {
    if (!ccOpen) return;
    const panel = document.getElementById(panelId);
    panel?.querySelector<HTMLElement>('[role="tab"][aria-selected="true"]')?.focus();
  }, [ccOpen, movieId, panelId]);

  useEffect(() => {
    if (!settingsOpen) return;
    const menu = menuRef.current;
    if (settingsSection === 'root') {
      focusFirstWithin(menu);
      return;
    }
    const checked = menu?.querySelector<HTMLElement>('[role="menuitemradio"][aria-checked="true"]');
    (checked ?? focusableWithin(menu)[1] ?? menu)?.focus();
  }, [settingsOpen, settingsSection]);

  useEffect(() => {
    if (!mediaElement) return;
    const sync = () => setLiveRate(mediaElement.playbackRate);
    sync();
    mediaElement.addEventListener('ratechange', sync);
    return () => mediaElement.removeEventListener('ratechange', sync);
  }, [mediaElement]);

  /** FR-009: Find more subtitles opens the in-player popup over the still-playing video. */
  const openFindDialog = useCallback(() => {
    findOpenRef.current = true;
    setFindDialog({ movieId, open: true });
  }, [movieId]);

  /**
   * FR-011: the one common dismiss path. Every dismissal control runs it, it leaves playback
   * state and position untouched, keeps the CC panel open, and returns focus to
   * **Find more subtitles**. The ref guard makes the dismissal and the focus return happen once
   * even when a page Escape and a `fullscreenchange` exit race.
   */
  const dismissFindDialog = useCallback(() => {
    if (!findOpenRef.current) return;
    findOpenRef.current = false;
    // FR-014: the popup closes, focus returns and the dialog-only search detaches once.
    acquisition.detachSearch();
    setFindDialog({ movieId, open: false });
    const trigger = findMoreRef.current;
    if (trigger?.isConnected) trigger.focus();
    else regionRef.current?.focus();
  }, [acquisition, movieId]);

  /**
   * FR-024/FR-025: after the whole batch settles the track list reloads once and the first
   * successful row in display order becomes the active track with its captions. When every row
   * succeeded the popup closes; a failed or expired row keeps it open (FR-025).
   */
  const settledBatchIdRef = useRef<number | null>(null);
  const batchRowsRef = useRef(acquisition.batch?.rows ?? []);
  /** FR-028: a total-failure reload must not drop the track the viewer was watching. */
  const reselectTrackIdRef = useRef<string | null>(null);
  const settledBatch = acquisition.settledBatch;
  const batchRows = acquisition.batch?.rows;
  const refreshAfterDownload = subtitles.refreshAfterDownload;
  const retryTrackList = subtitles.retryList;
  const watchedTrackId = subtitles.selection?.trackId ?? null;
  useEffect(() => {
    batchRowsRef.current = batchRows ?? [];
  }, [batchRows]);
  useEffect(() => {
    if (!settledBatch || settledBatch.movieId !== movieId) return;
    if (settledBatch.id === settledBatchIdRef.current) return;
    settledBatchIdRef.current = settledBatch.id;
    if (settledBatch.track) {
      refreshAfterDownload(settledBatch.track);
    } else {
      reselectTrackIdRef.current = watchedTrackId;
      retryTrackList();
    }
    const rows = batchRowsRef.current;
    const allSucceeded = rows.length > 0 && rows.every((row) => row.status === 'done');
    if (allSucceeded) dismissFindDialog();
  }, [
    dismissFindDialog,
    movieId,
    refreshAfterDownload,
    retryTrackList,
    settledBatch,
    watchedTrackId,
  ]);

  const { listStatus: trackListStatus, tracks: installedTracks, select: selectTrack } = subtitles;
  useEffect(() => {
    const pending = reselectTrackIdRef.current;
    if (!pending || trackListStatus !== 'ready') return;
    reselectTrackIdRef.current = null;
    if (subtitles.selection === null && installedTracks.some((track) => track.id === pending)) {
      selectTrack(pending);
    }
  }, [installedTracks, selectTrack, subtitles.selection, trackListStatus]);

  const restoreTriggerFocus = useCallback((opened: 'cc' | 'menu') => {
    const trigger = opened === 'cc' ? ccTriggerRef.current : gearTriggerRef.current;
    if (trigger?.isConnected) {
      trigger.focus();
      return;
    }
    regionRef.current?.focus();
  }, []);

  const closeSurface = useCallback(
    (surface: 'cc' | 'menu') => {
      if (surface === 'cc') setCcSurface(freshSurface(movieId));
      else setSettingsState(freshSettings(movieId));
    },
    [movieId],
  );

  const closeSurfaceAndRestore = useCallback(
    (surface: 'cc' | 'menu') => {
      const wasOpen = surface === 'cc' ? ccOpenRef.current : menuOpenRef.current;
      closeSurface(surface);
      if (wasOpen) restoreTriggerFocus(surface);
    },
    [closeSurface, restoreTriggerFocus],
  );

  const openSurface = useCallback(
    (surface: 'cc' | 'menu') => {
      cancelPendingClick();
      if (surface === 'cc') {
        setSettingsState(freshSettings(movieId));
        setCcSurface({ movieId, open: true, tab: 'subtitles' });
      } else {
        setCcSurface(freshSurface(movieId));
        setSettingsState({ movieId, open: true, section: 'root' });
      }
    },
    [cancelPendingClick, movieId],
  );

  const openSettingsSection = useCallback(
    (section: 'speed' | 'boost') => {
      cancelPendingClick();
      setSettingsState((current) => ({ ...current, movieId, open: true, section }));
    },
    [cancelPendingClick, movieId],
  );

  const selectTab = useCallback(
    (tab: SubtitlePanelTab) => {
      setCcSurface((current) => ({ ...freshSurface(movieId), open: current.open, tab }));
    },
    [movieId],
  );

  const toggleCcPanel = useCallback(() => {
    if (ccOpen) {
      closeSurfaceAndRestore('cc');
      return;
    }
    openSurface('cc');
  }, [ccOpen, closeSurfaceAndRestore, openSurface]);

  const toggleSettings = useCallback(() => {
    if (settingsOpen) {
      closeSurfaceAndRestore('menu');
      return;
    }
    openSurface('menu');
  }, [openSurface, closeSurfaceAndRestore, settingsOpen]);

  const selectRate = useCallback(
    (rate: number) => {
      const video = videoRef.current;
      if (!video) return;
      video.playbackRate = rate;
      setLiveRate(rate);
      closeSurfaceAndRestore('menu');
    },
    [closeSurfaceAndRestore, videoRef],
  );

  const selectBoost = useCallback(
    (percent: number) => {
      setBoost(percent);
      closeSurfaceAndRestore('menu');
    },
    [closeSurfaceAndRestore, setBoost],
  );

  const handleMenuKeyDown = useCallback((event: ReactKeyboardEvent<HTMLDivElement>) => {
    const menu = menuRef.current;
    if (!menu) return;
    const items = focusableWithin(menu);
    const index = items.indexOf(event.target as HTMLElement);
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      if (items.length === 0) return;
      event.preventDefault();
      const step = event.key === 'ArrowDown' ? 1 : -1;
      const next = (index + step + items.length) % items.length;
      items[next].focus();
      return;
    }
    if (event.key !== 'Enter' && event.key !== ' ') return;
    if (index < 0) return;
    event.preventDefault();
    items[index].click();
  }, []);

  const desiredTrackIdRef = useRef<string | null>(null);

  const assignVideo = useCallback(
    (element: HTMLVideoElement | null) => {
      videoRef.current = element;
      setMediaElement(element);
    },
    [videoRef],
  );

  useEffect(() => {
    desiredTrackIdRef.current = desiredTrackId;
    applySubtitleTrackModes(mediaElement, desiredTrackId);
  }, [desiredTrackId, mediaElement]);

  useEffect(
    () => watchSubtitleTrackModes(mediaElement, () => desiredTrackIdRef.current),
    [mediaElement],
  );

  useEffect(() => {
    if (!mediaElement) return;
    const measure = () => {
      const rect = mediaElement.getBoundingClientRect();
      setSurfaceWidthPx(rect.width > 0 ? rect.width : DEFAULT_SURFACE_WIDTH_PX);
      setIsFullscreen(Boolean(document.fullscreenElement));
    };
    measure();
    window.addEventListener('resize', measure);
    document.addEventListener('fullscreenchange', measure);
    return () => {
      window.removeEventListener('resize', measure);
      document.removeEventListener('fullscreenchange', measure);
    };
  }, [mediaElement]);

  useEffect(() => {
    if (surfaceWidthPx > NARROW_VOLUME_SLIDER_PX) return;
    const range = volumeRangeRef.current;
    if (!range) return;
    if (document.activeElement !== range) return;
    focusElement(muteButtonRef.current);
  }, [surfaceWidthPx]);

  const assignChrome = useCallback((element: HTMLElement | null) => {
    if (!element) return;
    chromeRef.current = element;
    element.removeAttribute('role');
    element.removeAttribute('aria-label');
  }, []);

  const assignMute = useCallback((element: HTMLElement | null) => {
    muteButtonRef.current = element;
  }, []);

  const assignVolumeRange = useCallback((element: HTMLElement | null) => {
    volumeRangeRef.current = element;
  }, []);

  useEffect(() => {
    const panel = () => document.getElementById(panelId);
    const withinSurface = (node: unknown): boolean =>
      isContainedInAny(node, [panel(), menuRef.current]);
    const withinTrigger = (node: unknown): boolean =>
      isContainedInAny(node, [ccTriggerRef.current, gearTriggerRef.current]);

    const onPointerDown = (event: Event) => {
      // While the popup is open the backdrop owns the pointer handling (FR-011).
      if (findOpenRef.current) return;
      const cc = ccOpenRef.current;
      const menu = menuOpenRef.current;
      if (!cc && !menu) return;
      const path = typeof event.composedPath === 'function' ? event.composedPath() : [];
      if (path.some((node) => withinSurface(node) || withinTrigger(node))) return;
      if (cc) closeSurface('cc');
      if (menu) closeSurface('menu');
    };

    document.addEventListener('pointerdown', onPointerDown);
    return () => {
      document.removeEventListener('pointerdown', onPointerDown);
    };
  }, [closeSurface, panelId]);

  /** FR-011: latest native-fullscreen exit handler, read by the once-only listener below. */
  const fullscreenChangeRef = useRef<() => void>(() => undefined);

  useEffect(() => {
    fullscreenChangeRef.current = () => {
      cancelPendingClick();
      const fullscreen = document.fullscreenElement !== null;
      const previous = lastFullscreenRef.current;
      lastFullscreenRef.current = fullscreen;
      const exited = previous === null ? !fullscreen : previous && !fullscreen;
      if (!exited) return;
      // FR-011: leaving native fullscreen with the popup open re-enters the same dismiss path
      // once and keeps the CC panel open and rendered; playback is untouched.
      if (findOpenRef.current) {
        dismissFindDialog();
        return;
      }
      const cc = ccOpenRef.current;
      const menu = menuOpenRef.current;
      if (!cc && !menu) return;
      if (cc) closeSurfaceAndRestore('cc');
      if (menu) closeSurfaceAndRestore('menu');
    };
  }, [cancelPendingClick, closeSurfaceAndRestore, dismissFindDialog]);

  useEffect(() => {
    // Subscribed once. Re-subscribing on every render lost the exit: an earlier fullscreenchange
    // listener re-rendered the player mid-dispatch, and the DOM skips a listener removed during
    // dispatch while its replacement only runs from the next event on.
    const onFullscreenChange = () => fullscreenChangeRef.current();
    document.addEventListener('fullscreenchange', onFullscreenChange);
    return () => document.removeEventListener('fullscreenchange', onFullscreenChange);
  }, []);

  const handleEscapeKey = useCallback(
    (event: ReactKeyboardEvent<HTMLElement>): boolean => {
      if (event.key !== 'Escape') return false;
      const cc = ccOpenRef.current;
      const menu = menuOpenRef.current;
      if (cc || menu) {
        event.preventDefault();
        if (cc) closeSurfaceAndRestore('cc');
        if (menu) closeSurfaceAndRestore('menu');
        return true;
      }
      if (exitFullscreenIfActive()) event.preventDefault();
      return true;
    },
    [closeSurfaceAndRestore],
  );

  const handleTabKey = useCallback(
    (event: ReactKeyboardEvent<HTMLElement>): boolean => {
      if (event.key !== 'Tab') return false;
      const activeSurface = menuOpenRef.current
        ? menuRef.current
        : ccOpenRef.current
          ? document.getElementById(panelId)
          : null;
      if (!activeSurface) return false;
      const items = focusableWithin(activeSurface);
      if (items.length === 0) return false;
      const active = document.activeElement;
      const first = items[0];
      const last = items[items.length - 1];
      if (!event.shiftKey && active === last) {
        event.preventDefault();
        first.focus();
        return true;
      }
      if (event.shiftKey && active === first) {
        event.preventDefault();
        last.focus();
        return true;
      }
      if (active === null || !activeSurface.contains(active)) {
        event.preventDefault();
        first.focus();
        return true;
      }
      return false;
    },
    [panelId],
  );

  const handleToggleKey = useCallback(
    (event: ReactKeyboardEvent<HTMLElement>): boolean => {
      switch (event.key) {
        case ' ':
          if (ownsSpaceActivation(event.target)) return true;
          event.preventDefault();
          togglePlay();
          return true;
        case 'k':
          event.preventDefault();
          togglePlay();
          return true;
        case 'm':
          event.preventDefault();
          toggleMute();
          return true;
        default:
          return false;
      }
    },
    [toggleMute, togglePlay],
  );

  const handleDelayKey = useCallback(
    (event: ReactKeyboardEvent<HTMLElement>): boolean => {
      if (event.ctrlKey || event.altKey || event.metaKey) return false;
      let direction: SubtitleDelayDirection | null = null;
      if (event.key === 'h' || event.key === 'H') direction = 'later';
      else if (event.key === 'g' || event.key === 'G') direction = 'earlier';
      if (direction === null) return false;
      event.preventDefault();
      if (!timingEnabled || !mediaElement || mediaElement.paused) return true;
      options.adjustDelay(direction, event.shiftKey);
      return true;
    },
    [timingEnabled, mediaElement, options],
  );

  const surfaceOwnsArrows = useCallback((): boolean => {
    const target = document.activeElement;
    if (isContainedInAny(target, [menuRef.current])) return true;
    return target instanceof HTMLElement && target.closest(SLIDER_SELECTOR) !== null;
  }, []);

  const handleSeekKey = useCallback(
    (event: ReactKeyboardEvent<HTMLElement>): boolean => {
      switch (event.key) {
        case 'ArrowRight':
          if (surfaceOwnsArrows()) return false;
          event.preventDefault();
          seekBy(SEEK_STEP_SECONDS);
          return true;
        case 'ArrowLeft':
          if (surfaceOwnsArrows()) return false;
          event.preventDefault();
          seekBy(-SEEK_STEP_SECONDS);
          return true;
        case 'f':
          event.preventDefault();
          if (!exitFullscreenIfActive()) enterFullscreen(regionRef.current);
          return true;
        default:
          return false;
      }
    },
    [seekBy, surfaceOwnsArrows],
  );

  const handleKeyDown = useCallback(
    (event: ReactKeyboardEvent<HTMLElement>) => {
      if (event.defaultPrevented) return;
      // FR-013: while the popup is open the player hotkeys are off, so Space and the arrow keys
      // never reach the pause or seek handlers from a shell control outside the dialog either.
      if (findOpenRef.current) return;
      if (!isPlayerOwned(event.target, regionRef.current)) return;
      if (isExcludedTarget(event.target)) return;
      if (handleEscapeKey(event)) return;
      if (handleTabKey(event)) return;
      if (handleToggleKey(event)) return;
      if (handleDelayKey(event)) return;
      handleSeekKey(event);
    },
    [handleDelayKey, handleEscapeKey, handleSeekKey, handleTabKey, handleToggleKey],
  );

  const handleVideoClick = useCallback(
    (event: ReactMouseEvent<HTMLElement>) => {
      cancelPendingClick();
      if (event.detail > 1) return;
      pendingClickRef.current = window.setTimeout(() => {
        pendingClickRef.current = null;
        togglePlay();
      }, CLICK_ARBITRATION_MS);
    },
    [cancelPendingClick, togglePlay],
  );

  const handleVideoDoubleClick = useCallback(() => {
    cancelPendingClick();
    if (!exitFullscreenIfActive()) enterFullscreen(frameRef.current);
  }, [cancelPendingClick]);

  const settingsItems =
    settingsSection === 'root'
      ? [
          { label: SPEED_LABEL, value: playbackRateLabel(liveRate), section: 'speed' as const },
          ...(boostSupported
            ? [
                {
                  label: VOLUME_BOOST_LABEL,
                  value: boostValueLabel(boostPercent),
                  section: 'boost' as const,
                },
              ]
            : []),
        ]
      : [];

  return (
    <section
      ref={regionRef}
      className="browser-player"
      aria-label={playerRegionLabel(title)}
      tabIndex={-1}
      onKeyDown={handleKeyDown}
    >
      <div className="browser-player-frame" ref={frameRef}>
        <MediaController
          ref={assignChrome}
          noHotkeys
          gesturesDisabled
          className="browser-player-chrome"
        >
          <video
            key={elementKey}
            ref={assignVideo}
            slot="media"
            className="browser-player-video"
            playsInline
            onClick={handleVideoClick}
            onDoubleClick={handleVideoDoubleClick}
            onContextMenu={cancelPendingClick}
          >
            {tracks.map((track) => {
              const active = showTrack && selection?.trackId === track.id;
              return (
                <track
                  ref={trackRef}
                  key={active ? `${track.id}@${selection?.src ?? ''}` : track.id}
                  kind="subtitles"
                  label={track.label}
                  srcLang={track.language}
                  src={active ? selection?.src : undefined}
                  data-track-id={track.id}
                />
              );
            })}
          </video>
          <MediaLoadingIndicator slot="centered-chrome" noAutohide />
          <MediaControlBar className="browser-player-bar" onPointerDownCapture={cancelPendingClick}>
            <div className="browser-player-row" data-player-row="seek">
              <MediaTimeRange />
            </div>
            <div className="browser-player-row" data-player-row="controls">
              <div className="browser-player-group" data-player-group="primary">
                <MediaPlayButton />
                <span className="browser-player-volume" data-player-volume="">
                  <MediaMuteButton ref={assignMute} />
                  <MediaVolumeRange ref={assignVolumeRange} />
                </span>
                <MediaTimeDisplay showDuration={surfaceWidthPx > NARROW_DURATION_PX} noToggle />
              </div>
              <div className="browser-player-group" data-player-group="secondary">
                <button
                  ref={ccTriggerRef}
                  type="button"
                  className="browser-player-trigger"
                  aria-label={SUBTITLES_LABEL}
                  aria-expanded={ccOpen}
                  aria-controls={panelId}
                  onClick={toggleCcPanel}
                >
                  {SUBTITLES_TRIGGER_COPY}
                </button>
                <button
                  ref={gearTriggerRef}
                  type="button"
                  className="browser-player-trigger"
                  aria-label={SETTINGS_LABEL}
                  aria-haspopup="menu"
                  aria-expanded={settingsOpen}
                  aria-controls={menuId}
                  onClick={toggleSettings}
                >
                  <GearIcon />
                </button>
                <MediaFullscreenButton />
              </div>
            </div>
          </MediaControlBar>
          <div
            className="browser-player-surfaces"
            {...{ noautohide: '' }}
            onPointerDownCapture={cancelPendingClick}
          >
            <div
              ref={menuRef}
              id={menuId}
              className="browser-player-menu"
              role="menu"
              aria-label={SETTINGS_LABEL}
              hidden={!settingsOpen}
              onKeyDown={handleMenuKeyDown}
            >
              {settingsOpen ? (
                <p className="browser-player-menu-header">{settingsHeaderLabel(settingsSection)}</p>
              ) : null}
              {settingsItems.map((item) => (
                <button
                  key={item.section}
                  type="button"
                  role="menuitem"
                  className="browser-player-menu-item"
                  aria-haspopup="true"
                  aria-expanded={false}
                  onClick={() => openSettingsSection(item.section)}
                >
                  <span className="browser-player-menu-label">{item.label}</span>
                  <span className="browser-player-menu-value">{item.value}</span>
                </button>
              ))}
              {settingsOpen && settingsSection === 'speed' ? (
                <MenuRadioList
                  items={PLAYBACK_RATE_OPTIONS.map((rate) => ({
                    key: rate,
                    label: playbackRateLabel(rate),
                    checked: rate === liveRate,
                  }))}
                  onSelect={selectRate}
                />
              ) : null}
              {settingsOpen && settingsSection === 'boost' ? (
                <MenuRadioList
                  items={boostOptions.map((percent) => ({
                    key: percent,
                    label: boostOptionLabel(percent),
                    checked: percent === boostPercent,
                    boostOption: percent,
                  }))}
                  onSelect={selectBoost}
                />
              ) : null}
            </div>
            {ccOpen ? (
              <SubtitlePanel
                title={title}
                panelId={panelId}
                activeTab={ccTab}
                movieId={Number(movieId)}
                playback={subtitles}
                narrowPlayer={surfaceWidthPx < NARROW_PLAYER_WIDTH_PX}
                onTabChange={selectTab}
                onClose={() => closeSurfaceAndRestore('cc')}
                onFindMore={openFindDialog}
                findMoreRef={findMoreRef}
                options={{
                  delayMs: options.delayMs,
                  timingEnabled,
                  timingStatus: timing.status,
                  automaticDelayMs: timing.automaticDelayMs,
                  delayIsAutomatic: options.delayIsAutomatic,
                  style: options.style,
                  onAdjustDelay: options.adjustDelay,
                  onResetDelay: options.resetDelay,
                  onUpdateStyle: options.updateStyle,
                  onResetStyle: options.resetStyle,
                }}
              />
            ) : null}
            <CaptionOverlay
              surface={isFullscreen ? 'fullscreen' : 'windowed'}
              cues={timingEnabled ? activeCues : []}
              style={options.style}
              surfaceWidthPx={surfaceWidthPx}
            />
            {findOpen ? (
              <FindSubtitlesDialog
                title={title}
                year={year}
                narrowPlayer={surfaceWidthPx < NARROW_PLAYER_WIDTH_PX}
                acquisition={acquisition}
                playback={subtitles}
                onDismiss={dismissFindDialog}
              />
            ) : null}
          </div>
        </MediaController>
      </div>

      <div className="browser-player-state" role="status" aria-live="polite">
        {(status === 'loading' || status === 'buffering') && (
          <p className="browser-player-state-line">{LOADING_COPY}</p>
        )}
        {status === 'preparing' && <p className="browser-player-state-line">{PREPARING_COPY}</p>}
        {status === 'autoplay-blocked' && (
          <p className="browser-player-state-line">{AUTOPLAY_BLOCKED_COPY}</p>
        )}
        {status === 'ended' && <p className="sr-only">{ENDED_ANNOUNCEMENT}</p>}
      </div>

      {status === 'error' ? (
        <div className="browser-player-actions">
          <p role="alert" className="browser-player-error">
            {ERROR_COPY}
          </p>
          <button
            type="button"
            className="lamu-action-primary"
            aria-label={retryLabel(title)}
            onClick={retry}
          >
            {RETRY_COPY}
          </button>
          {localPlayEnabled && onOpenLocal ? (
            <button
              type="button"
              className="lamu-action-quiet"
              aria-label={openLocalLabel(title)}
              onClick={onOpenLocal}
            >
              {OPEN_LOCAL_COPY}
            </button>
          ) : null}
        </div>
      ) : null}
    </section>
  );
}
