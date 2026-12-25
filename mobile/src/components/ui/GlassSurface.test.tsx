import { act, render, screen } from '@testing-library/react-native';
import { isGlassEffectAPIAvailable, isLiquidGlassAvailable } from 'expo-glass-effect';
import { AccessibilityInfo, Platform, StyleSheet, Text } from 'react-native';

import { glassTones, palettes } from '@/theme/tokens';

import { canUseLiquidGlass, GlassSurface } from './GlassSurface';

const liquid = isLiquidGlassAvailable as jest.Mock;
const api = isGlassEffectAPIAvailable as jest.Mock;
const addListener = AccessibilityInfo.addEventListener as jest.Mock;
const reduceEnabled = AccessibilityInfo.isReduceTransparencyEnabled as jest.Mock;

function setGlassAvailable(on: boolean) {
  liquid.mockReturnValue(on);
  api.mockReturnValue(on);
}

/** The listener GlassSurface gave AccessibilityInfo for 'reduceTransparencyChanged' (the latest one). */
function reduceListener(): (value: boolean) => void {
  const calls = addListener.mock.calls.filter((c) => c[0] === 'reduceTransparencyChanged');
  return calls[calls.length - 1][1];
}

/** Rendered as the glass view (the mocked GlassView keeps its glass props) or as the paper fallback. */
function isGlass(testID: string): boolean {
  return screen.getByTestId(testID).props.glassEffectStyle === 'regular';
}

afterEach(() => {
  setGlassAvailable(false);
  reduceEnabled.mockImplementation(() => Promise.resolve(false));
});

describe('canUseLiquidGlass', () => {
  const os = Platform.OS;
  afterEach(() => {
    Platform.OS = os;
  });

  it('is false on Android whatever the module says', () => {
    setGlassAvailable(true);
    Platform.OS = 'android';
    expect(canUseLiquidGlass()).toBe(false);
  });

  it('needs both Liquid Glass and the UIGlassEffect API on iOS', () => {
    Platform.OS = 'ios';
    expect(canUseLiquidGlass()).toBe(false);
    liquid.mockReturnValue(true);
    expect(canUseLiquidGlass()).toBe(false);
    api.mockReturnValue(true);
    expect(canUseLiquidGlass()).toBe(true);
  });

  it('falls back when the native module throws', () => {
    Platform.OS = 'ios';
    liquid.mockImplementation(() => {
      throw new Error('no module');
    });
    expect(canUseLiquidGlass()).toBe(false);
    liquid.mockReset();
  });
});

describe('GlassSurface', () => {
  it('is the paper view, with its paper style, where glass is unavailable', async () => {
    await render(
      <GlassSurface testID="s" className="rounded-pill" paperStyle={{ backgroundColor: palettes.light.paper }}>
        <Text>Inside</Text>
      </GlassSurface>,
    );
    expect(isGlass('s')).toBe(false);
    expect(StyleSheet.flatten(screen.getByTestId('s').props.style)).toEqual(
      expect.objectContaining({ backgroundColor: palettes.light.paper }),
    );
    expect(screen.getByText('Inside')).toBeTruthy();
  });

  it('is light glass (paper tint, light scheme) where Liquid Glass is available', async () => {
    setGlassAvailable(true);
    await render(<GlassSurface testID="s" paperStyle={{ backgroundColor: palettes.light.paper }} />);
    const view = screen.getByTestId('s');
    expect(isGlass('s')).toBe(true);
    expect(view.props.tintColor).toBe(glassTones.lightTint);
    expect(view.props.colorScheme).toBe('light');
    expect(view.props.isInteractive).toBe(false);
    // The paper style never reaches the glass.
    expect(JSON.stringify(view.props.style ?? null)).not.toContain(palettes.light.paper);
  });

  it('uses the ink tint and the press response for ink buttons', async () => {
    setGlassAvailable(true);
    await render(<GlassSurface testID="s" tone="ink" interactive />);
    expect(screen.getByTestId('s').props.tintColor).toBe(glassTones.inkTint);
    expect(screen.getByTestId('s').props.isInteractive).toBe(true);
  });

  it('turns to paper when Reduce Transparency is on, and back when it goes off', async () => {
    setGlassAvailable(true);
    reduceEnabled.mockImplementation(() => Promise.resolve(true));
    await render(<GlassSurface testID="s" />);
    expect(isGlass('s')).toBe(false);

    await act(async () => reduceListener()(false));
    expect(isGlass('s')).toBe(true);

    await act(async () => reduceListener()(true));
    expect(isGlass('s')).toBe(false);

    // Leave the shared setting off for the other tests.
    await act(async () => reduceListener()(false));
  });

  it('follows a forced look regardless of the device', async () => {
    await render(<GlassSurface testID="s" glass />);
    expect(isGlass('s')).toBe(true);
  });
});

describe('glass legibility (WCAG AA)', () => {
  const rgb = (hex: string) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16));
  const rgba = (c: string) => c.match(/[\d.]+/g)!.map(Number);
  const lum = ([r, g, b]: number[]) => {
    const f = (v: number) => {
      const s = v / 255;
      return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
    };
    return 0.2126 * f(r) + 0.7152 * f(g) + 0.0722 * f(b);
  };
  const contrast = (a: number[], b: number[]) => {
    const [hi, lo] = [lum(a), lum(b)].sort((x, y) => y - x);
    return (hi + 0.05) / (lo + 0.05);
  };
  /** The tint over the darkest thing that can scroll under it (pure ink), ignoring the system's own frosting. */
  const over = (tint: string, ground: number[]) => {
    const [r, g, b, a] = rgba(tint);
    return [r, g, b].map((v, i) => v * a + ground[i] * (1 - a));
  };

  it('keeps muted labels >= 4.5:1 on light glass over an ink photo', () => {
    const ground = over(glassTones.lightTint, rgb(palettes.light.ink));
    expect(contrast(rgb(palettes.light.muted), ground)).toBeGreaterThanOrEqual(4.5);
    expect(contrast(rgb(palettes.light.ink), ground)).toBeGreaterThanOrEqual(4.5);
  });

  it('keeps cream glyphs >= 4.5:1 on ink glass over a white photo', () => {
    const ground = over(glassTones.inkTint, [255, 255, 255]);
    expect(contrast(rgb(palettes.light.cream), ground)).toBeGreaterThanOrEqual(4.5);
  });
});
