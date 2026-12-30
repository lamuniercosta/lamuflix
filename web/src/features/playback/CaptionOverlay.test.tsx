import { render } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import CaptionOverlay from './CaptionOverlay';
import { DEFAULT_SUBTITLE_STYLE, type SubtitleStyleProfile } from './subtitlePreferences';

function style(overrides: Partial<SubtitleStyleProfile> = {}): SubtitleStyleProfile {
  return { ...DEFAULT_SUBTITLE_STYLE, ...overrides };
}

function overlay(container: HTMLElement): HTMLElement {
  const element = container.querySelector<HTMLElement>('[data-testid="caption-overlay"]');
  if (!element) throw new Error('expected the overlay to render');
  return element;
}

function boxes(container: HTMLElement): HTMLElement[] {
  return Array.from(container.querySelectorAll<HTMLElement>('[data-testid="caption-box"]'));
}

function renderLive(profile: SubtitleStyleProfile, surfaceWidthPx: number) {
  return render(
    <CaptionOverlay
      surface="windowed"
      cues={[{ id: 'a', text: 'Caption' }]}
      style={profile}
      surfaceWidthPx={surfaceWidthPx}
    />,
  );
}

describe('CaptionOverlay sizing', () => {
  it('scales from the preview reference width before applying the user percentage', () => {
    const widths = [50, 100, 200].map((textSize) => {
      const { container } = render(
        <CaptionOverlay
          surface="preview"
          cues={[]}
          style={style({ textSize })}
          surfaceWidthPx={320}
        />,
      );
      return boxes(container)[0].style.fontSize;
    });
    expect(widths).toEqual(['7px', '14px', '28px']);
  });

  it('clamps the surface base only, so the user percentage always changes the result', () => {
    const windowed = [50, 100, 200].map(
      (textSize) => boxes(renderLive(style({ textSize }), 640).container)[0].style.fontSize,
    );
    expect(windowed).toEqual(['10px', '20px', '40px']);

    const fullscreen = [50, 100, 200].map((textSize) => {
      const { container } = render(
        <CaptionOverlay
          surface="fullscreen"
          cues={[{ id: 'a', text: 'Caption' }]}
          style={style({ textSize })}
          surfaceWidthPx={1920}
        />,
      );
      return boxes(container)[0].style.fontSize;
    });
    expect(fullscreen).toEqual(['24px', '48px', '96px']);
  });
});

describe('CaptionOverlay', () => {
  it('renders nothing when live with no active cues, taking no space', () => {
    const { container } = render(
      <CaptionOverlay surface="windowed" cues={[]} style={style()} surfaceWidthPx={640} />,
    );
    expect(container.querySelector('[data-testid="caption-overlay"]')).toBeNull();
  });

  it('renders multiple cues in order and preserves line breaks', () => {
    const { container } = render(
      <CaptionOverlay
        surface="windowed"
        style={style()}
        surfaceWidthPx={640}
        cues={[
          { id: 'a', text: 'First cue' },
          { id: 'b', text: 'Line one\nLine two' },
        ]}
      />,
    );
    const rendered = boxes(container);
    expect(rendered).toHaveLength(2);
    expect(rendered[0].textContent).toBe('First cue');
    expect(rendered[1].textContent).toBe('Line one\nLine two');
    expect(rendered[1].style.whiteSpace).toBe('pre-wrap');
  });

  it('renders hostile markup as inert text with no dangerous elements or handlers', () => {
    const hostile: Array<[string, string]> = [
      ['<img src="x" onerror="alert(1)">', ''],
      ['<svg onload="alert(1)"></svg>', ''],
      ['<a href="javascript:alert(1)">link</a>', 'link'],
      ['<span style="background:url(javascript:alert(1))">styled</span>', 'styled'],
    ];
    const { container } = render(
      <CaptionOverlay
        surface="windowed"
        style={style()}
        surfaceWidthPx={640}
        cues={hostile.map(([text], index) => ({ id: `cue-${index}`, text }))}
      />,
    );

    const rendered = boxes(container);
    expect(rendered.map((box) => box.textContent)).toEqual(hostile.map(([, text]) => text));
    expect(container.querySelector('img')).toBeNull();
    expect(container.querySelector('svg')).toBeNull();
    expect(container.querySelector('a')).toBeNull();
    expect(container.querySelector('span span')).toBeNull();
    expect(container.querySelector('[onerror]')).toBeNull();
    expect(container.querySelector('[onload]')).toBeNull();
    expect(container.querySelector('[href]')).toBeNull();
    expect(
      Array.from(container.querySelectorAll('[style]')).some((node) =>
        (node.getAttribute('style') ?? '').includes('url('),
      ),
    ).toBe(false);
  });

  it('renders i and b cue markup as real italic and bold elements', () => {
    const { container } = render(
      <CaptionOverlay
        surface="windowed"
        style={style()}
        surfaceWidthPx={640}
        cues={[{ id: 'a', text: '&lt;i&gt;italic&lt;/i&gt; and &lt;b&gt;bold&lt;/b&gt;' }]}
      />,
    );
    const box = boxes(container)[0];
    const italic = box.querySelector('i');
    const bold = box.querySelector('b');
    expect(italic?.textContent).toBe('italic');
    expect(bold?.textContent).toBe('bold');
    expect(box.textContent).toBe('italic and bold');
    expect(italic?.getAttribute('style')).toBeNull();
    expect(bold?.getAttribute('style')).toBeNull();
  });

  it('renders u cue markup as an underline element', () => {
    const { container } = render(
      <CaptionOverlay
        surface="windowed"
        style={style()}
        surfaceWidthPx={640}
        cues={[{ id: 'a', text: '&lt;u&gt;under&lt;/u&gt;' }]}
      />,
    );
    const underline = boxes(container)[0].querySelector('u');
    expect(underline?.textContent).toBe('under');
  });

  it('drops font tags, keeps the text, and leaves the profile colour in charge', () => {
    const { container } = render(
      <CaptionOverlay
        surface="windowed"
        style={style()}
        surfaceWidthPx={640}
        cues={[{ id: 'a', text: '&lt;font color=#FFFF00&gt;Qual é a regra?&lt;/font&gt;' }]}
      />,
    );
    const box = boxes(container)[0];
    expect(box.textContent).toBe('Qual é a regra?');
    expect(container.querySelector('font')).toBeNull();
    expect(box.style.color).toBe('rgb(255, 255, 255)');
  });

  it('decodes ampersands and less-than signs in cue text', () => {
    const { container } = render(
      <CaptionOverlay
        surface="windowed"
        style={style()}
        surfaceWidthPx={640}
        cues={[
          { id: 'a', text: 'Tom &amp; Jerry' },
          { id: 'b', text: 'a &lt; b' },
        ]}
      />,
    );
    const rendered = boxes(container);
    expect(rendered[0].textContent).toBe('Tom & Jerry');
    expect(rendered[1].textContent).toBe('a < b');
  });
});

describe('CaptionOverlay player auto-hide', () => {
  it.each(['windowed', 'fullscreen'] as const)(
    'opts out of media-chrome auto-hide on the %s surface so captions stay visible',
    (surface) => {
      const { container } = render(
        <CaptionOverlay
          surface={surface}
          cues={[{ id: 'a', text: 'Caption' }]}
          style={style()}
          surfaceWidthPx={640}
        />,
      );
      expect(overlay(container).hasAttribute('noautohide')).toBe(true);
    },
  );
});
