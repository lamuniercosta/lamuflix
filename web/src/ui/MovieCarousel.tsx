import {
  Children,
  isValidElement,
  useCallback,
  useEffect,
  useRef,
  useState,
  type KeyboardEvent,
  type ReactNode,
} from 'react';
import { ArrowLeftIcon, ArrowRightIcon } from './icons';
import './MovieCarousel.css';

const EDGE_TOLERANCE = 1;
const PAGE_FRACTION = 0.9;

export interface MovieCarouselProps {
  label: string;
  variant?: 'default' | 'row';
  children?: ReactNode;
}

type Bounds = {
  canScroll: boolean;
  atStart: boolean;
  atEnd: boolean;
};

const FITTED_BOUNDS: Bounds = { canScroll: false, atStart: true, atEnd: true };

function readBounds(viewport: HTMLElement): Bounds {
  const maxScroll = Math.max(0, viewport.scrollWidth - viewport.clientWidth);
  return {
    canScroll: maxScroll > EDGE_TOLERANCE,
    atStart: viewport.scrollLeft <= EDGE_TOLERANCE,
    atEnd: viewport.scrollLeft >= maxScroll - EDGE_TOLERANCE,
  };
}

function sameBounds(current: Bounds, next: Bounds): boolean {
  return (
    current.canScroll === next.canScroll &&
    current.atStart === next.atStart &&
    current.atEnd === next.atEnd
  );
}

type ItemRange = {
  start: number;
  end: number;
};

function itemRange(
  item: HTMLElement,
  viewport: HTMLElement,
  track: HTMLElement | null,
  index: number,
  count: number,
  scrollPosition: number,
): ItemRange {
  const rect = item.getBoundingClientRect();
  if (rect.width > 0) {
    const start = scrollPosition + (rect.left - viewport.getBoundingClientRect().left);
    return { start, end: start + rect.width };
  }
  if (item.offsetWidth > 0) {
    const start = item.offsetLeft - (track?.offsetLeft ?? 0);
    return { start, end: start + item.offsetWidth };
  }
  const width = count > 0 ? viewport.scrollWidth / count : 0;
  const start = index * width;
  return { start, end: start + width };
}

function fullyVisibleItems(
  items: HTMLElement[],
  viewport: HTMLElement,
  track: HTMLElement | null,
  scrollPosition: number,
): boolean[] {
  const viewportEnd = scrollPosition + viewport.clientWidth;
  return items.map((item, index) => {
    const range = itemRange(item, viewport, track, index, items.length, scrollPosition);
    return (
      range.end > range.start &&
      range.start >= scrollPosition - EDGE_TOLERANCE &&
      range.end <= viewportEnd + EDGE_TOLERANCE
    );
  });
}

function focusFirstFocusable(item: HTMLElement): void {
  const focusable = item.querySelector<HTMLElement>(
    'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])',
  );
  focusable?.focus();
}

function pageStep(viewport: HTMLElement, maxScroll: number): number {
  const step = Math.round(viewport.clientWidth * PAGE_FRACTION);
  return Math.min(maxScroll, Math.max(1, step));
}

export function MovieCarousel({ label, variant = 'default', children }: MovieCarouselProps) {
  const viewportRef = useRef<HTMLDivElement>(null);
  const trackRef = useRef<HTMLUListElement>(null);
  const [bounds, setBounds] = useState<Bounds>(FITTED_BOUNDS);

  const measure = useCallback(() => {
    const viewport = viewportRef.current;
    if (!viewport) return;
    const next = readBounds(viewport);
    setBounds((current) => (sameBounds(current, next) ? current : next));
  }, []);

  useEffect(() => {
    measure();
  }, [measure, children]);

  useEffect(() => {
    const viewport = viewportRef.current;
    if (!viewport) return;
    viewport.addEventListener('scroll', measure, { passive: true });
    let observer: ResizeObserver | undefined;
    if (typeof ResizeObserver !== 'undefined') {
      observer = new ResizeObserver(measure);
      observer.observe(viewport);
      if (trackRef.current) observer.observe(trackRef.current);
    }
    return () => {
      viewport.removeEventListener('scroll', measure);
      observer?.disconnect();
    };
  }, [measure]);

  const pageTarget = useCallback((direction: -1 | 1, viewport: HTMLElement): number | null => {
    const maxScroll = Math.max(0, viewport.scrollWidth - viewport.clientWidth);
    if (maxScroll <= 0) return null;
    const target = Math.min(
      Math.max(viewport.scrollLeft + direction * pageStep(viewport, maxScroll), 0),
      maxScroll,
    );
    return target === viewport.scrollLeft ? null : target;
  }, []);

  const scrollToTarget = useCallback((viewport: HTMLElement, target: number) => {
    const delta = target - viewport.scrollLeft;
    if (typeof viewport.scrollBy === 'function') {
      viewport.scrollBy({ left: delta });
    } else {
      viewport.scrollLeft = target;
    }
  }, []);

  const scrollPage = useCallback(
    (direction: -1 | 1) => {
      const viewport = viewportRef.current;
      if (!viewport) return;
      const target = pageTarget(direction, viewport);
      if (target === null) return;
      scrollToTarget(viewport, target);
      measure();
    },
    [measure, pageTarget, scrollToTarget],
  );

  const handleKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') return;
    const isRow = variant === 'row';
    if (isRow) {
      if (!event.currentTarget.contains(event.target as Node)) return;
    } else if (event.target !== event.currentTarget) {
      return;
    }
    event.preventDefault();
    const direction: -1 | 1 = event.key === 'ArrowRight' ? 1 : -1;
    if (!isRow) {
      scrollPage(direction);
      return;
    }
    const viewport = viewportRef.current;
    if (!viewport) return;
    const itemElements = Array.from(trackRef.current?.children ?? []) as HTMLElement[];
    const before = fullyVisibleItems(itemElements, viewport, trackRef.current, viewport.scrollLeft);
    const target = pageTarget(direction, viewport);
    if (target === null) return;
    scrollToTarget(viewport, target);
    measure();
    const after = fullyVisibleItems(itemElements, viewport, trackRef.current, target);
    const newlyVisibleIndex = after.findIndex((visible, index) => visible && !before[index]);
    if (newlyVisibleIndex >= 0) {
      const item = itemElements[newlyVisibleIndex];
      if (item) {
        focusFirstFocusable(item);
      }
    }
  };

  const items = Children.toArray(children);
  const isRow = variant === 'row';
  const showPrevious = !isRow || (bounds.canScroll && !bounds.atStart);
  const showNext = !isRow || (bounds.canScroll && !bounds.atEnd);

  const content = (
    <>
      <div className="movie-carousel-controls">
        {showPrevious ? (
          <button
            type="button"
            className="lamu-icon-button"
            aria-label="Previous"
            disabled={!bounds.canScroll || bounds.atStart}
            onClick={() => scrollPage(-1)}
          >
            <ArrowLeftIcon size={18} />
          </button>
        ) : null}
        {showNext ? (
          <button
            type="button"
            className="lamu-icon-button"
            aria-label="Next"
            disabled={!bounds.canScroll || bounds.atEnd}
            onClick={() => scrollPage(1)}
          >
            <ArrowRightIcon size={18} />
          </button>
        ) : null}
      </div>
      <div
        className="movie-carousel-viewport"
        ref={viewportRef}
        role="group"
        aria-label={label}
        tabIndex={0}
        onKeyDown={handleKeyDown}
      >
        <ul className="movie-carousel-track" ref={trackRef}>
          {items.map((child, index) => (
            <li
              className="movie-carousel-item"
              key={isValidElement(child) ? (child.key ?? index) : index}
            >
              {child}
            </li>
          ))}
        </ul>
      </div>
    </>
  );

  if (isRow) {
    return <div className="movie-carousel movie-carousel--row">{content}</div>;
  }

  return (
    <section className="movie-carousel" aria-label={label}>
      {content}
    </section>
  );
}
