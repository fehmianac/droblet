import { GlassView, isGlassEffectAPIAvailable, isLiquidGlassAvailable } from 'expo-glass-effect';
import { cssInterop } from 'nativewind';
import { createContext, useContext, useSyncExternalStore, type ReactNode } from 'react';
import { AccessibilityInfo, Platform, View, type StyleProp, type ViewProps, type ViewStyle } from 'react-native';

import { glassTones } from '@/theme/tokens';

cssInterop(GlassView, { className: 'style' });

/**
 * Whether this device can draw Apple's Liquid Glass at all: iOS 26+ built with the iOS 26 SDK
 * (`isLiquidGlassAvailable`) and the UIGlassEffect API present (`isGlassEffectAPIAvailable`, false on some
 * iOS 26 betas). Android, web and older iOS: false. Read once — it cannot change while the app runs.
 */
export function canUseLiquidGlass(): boolean {
  if (Platform.OS !== 'ios') return false;
  try {
    return isLiquidGlassAvailable() && isGlassEffectAPIAvailable();
  } catch {
    return false;
  }
}

/**
 * The iOS "Reduce Transparency" setting, shared by every surface: one AccessibilityInfo subscription however many
 * glass views are mounted, opened with the first and closed with the last.
 */
let reduceTransparency = false;
const reduceListeners = new Set<() => void>();
let reduceSub: { remove: () => void } | null = null;

function setReduceTransparency(value: boolean): void {
  if (value === reduceTransparency) return;
  reduceTransparency = value;
  reduceListeners.forEach((listener) => listener());
}

function subscribeReduceTransparency(listener: () => void): () => void {
  reduceListeners.add(listener);
  if (!reduceSub && Platform.OS === 'ios') {
    reduceSub = AccessibilityInfo.addEventListener('reduceTransparencyChanged', setReduceTransparency);
    void AccessibilityInfo.isReduceTransparencyEnabled()
      .then(setReduceTransparency)
      .catch(() => undefined);
  }
  return () => {
    reduceListeners.delete(listener);
    if (reduceListeners.size === 0 && reduceSub) {
      reduceSub.remove();
      reduceSub = null;
    }
  };
}

/** True while the iOS "Reduce Transparency" setting is on; follows the setting live. */
export function useReduceTransparency(): boolean {
  return useSyncExternalStore(
    subscribeReduceTransparency,
    () => reduceTransparency,
    () => false,
  );
}

/**
 * The one switch for the canvas rule "iOS 26+ · Liquid Glass" (owner decision 2026-12-25, "Cam malzeme, aynı
 * düzen"): glass only on iOS with Liquid Glass and Reduce Transparency off. Everywhere else every surface keeps
 * today's paper look exactly.
 */
export function useLiquidGlass(): boolean {
  const reduce = useReduceTransparency();
  return !reduce && canUseLiquidGlass();
}

type Props = Omit<ViewProps, 'style'> & {
  /** light — paper-tinted glass (tab bar, sheet, header buttons). ink — dark glass (Stilist circle, ink FABs). */
  tone?: 'light' | 'ink';
  /** System press response of the glass — for buttons. */
  interactive?: boolean;
  /** Layout classes shared by both looks (size, radius, padding, flex). */
  className?: string;
  /** Classes of the paper surface only (bg-paper, border-t border-line, shadow…): the fallback is today's view. */
  paperClassName?: string;
  /** Classes added only on glass. */
  glassClassName?: string;
  style?: StyleProp<ViewStyle>;
  /** Style of the paper surface only. */
  paperStyle?: StyleProp<ViewStyle>;
  /** Forces a look (tests, or a parent that already decided); default = `useLiquidGlass()`. */
  glass?: boolean;
  children?: ReactNode;
};

/**
 * A chrome surface that is Liquid Glass where the rule allows and the existing paper view otherwise. Only
 * floating chrome uses it — never cards, grids, images or fields (canvas sticky "iOS 26+ Liquid Glass — kurallar").
 */
export function GlassSurface({
  tone = 'light',
  interactive = false,
  className,
  paperClassName,
  glassClassName,
  style,
  paperStyle,
  glass,
  children,
  ...rest
}: Props) {
  const auto = useLiquidGlass();
  const onGlass = glass ?? auto;
  if (onGlass) {
    return (
      <GlassView
        {...rest}
        glassEffectStyle="regular"
        colorScheme="light"
        tintColor={tone === 'ink' ? glassTones.inkTint : glassTones.lightTint}
        isInteractive={interactive}
        className={`overflow-hidden ${className ?? ''} ${glassClassName ?? ''}`}
        style={style}
      >
        {children}
      </GlassView>
    );
  }
  return (
    <View {...rest} className={`${className ?? ''} ${paperClassName ?? ''}`} style={[style, paperStyle]}>
      {children}
    </View>
  );
}

/** Set by top bars: icon buttons inside draw as borderless glass circles where glass applies. */
const HeaderGlassContext = createContext(false);

/** Wraps a top bar (ScreenHeader, the logo rows of the tab roots) so its icon buttons become glass. */
export function GlassHeaderScope({ children }: { children: ReactNode }) {
  return <HeaderGlassContext.Provider value>{children}</HeaderGlassContext.Provider>;
}

/** True inside a top bar. */
export function useInGlassHeader(): boolean {
  return useContext(HeaderGlassContext);
}
