import { createContext, useEffect, useRef, useState, type ReactNode } from 'react';
import { Platform, useWindowDimensions, View, type ViewInstance } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

type Props = {
  children: ReactNode;
  /** Pad for the top safe area (default true). */
  top?: boolean;
  /** Pad for the bottom safe area — off when a tab bar or BottomActionBar handles it. */
  bottom?: boolean;
  className?: string;
};

/** A page sheet starts at the status bar's bottom edge, up to this much under it. */
const SHEET_SLACK = 12;

/**
 * How far below the window's top a page sheet really starts when `measureInWindow` leaves it out (0 = nothing to add).
 * Read by `KeyboardAvoider`.
 */
export const SheetOffsetContext = createContext(0);

/**
 * Cream screen background + safe areas. On iOS a screen shown in a page sheet (a `modal` presentation, or a screen
 * pushed inside one) starts below the status bar already, but the root safe-area inset still reports the status bar:
 * padding by it left an empty status-bar-high strip above the header (12c Parça bilgisi, the paywall ×). A screen
 * whose top sits lower than the window's top therefore drops the top inset. On iOS 27 `measureInWindow` answers y 0
 * inside a sheet, so its height tells too: exactly the window without the status bar (a tab root over the 86 paper
 * menu is shorter than that, a full screen taller).
 */
export function Screen({ children, top = true, bottom = false, className }: Props) {
  const insets = useSafeAreaInsets();
  const windowHeight = useWindowDimensions().height;
  const ref = useRef<ViewInstance>(null);
  const [sheet, setSheet] = useState({ on: false, unreported: 0 });
  const measure = () => {
    if (Platform.OS !== 'ios' || !top || insets.top <= 0) return;
    ref.current?.measureInWindow((_x, y, _width, height) => {
      const reported = typeof y === 'number' && y > insets.top / 2;
      const above = windowHeight - height;
      const byHeight = !reported && above >= insets.top - 1 && above <= insets.top + SHEET_SLACK;
      const next = { on: reported || byHeight, unreported: byHeight ? above : 0 };
      setSheet((prev) => (prev.on === next.on && prev.unreported === next.unreported ? prev : next));
    });
  };
  // Always the latest closure: the delayed measure must see the current window and insets.
  const latest = useRef(measure);
  useEffect(() => {
    latest.current = measure;
  });
  const settle = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  useEffect(() => () => clearTimeout(settle.current), []);
  return (
    <View
      ref={ref}
      onLayout={() => {
        measure();
        // Again once a presentation animation has settled (the first layout can happen mid-transition).
        clearTimeout(settle.current);
        settle.current = setTimeout(() => latest.current(), 450);
      }}
      className={`flex-1 bg-cream ${className ?? ''}`}
      style={{ paddingTop: top && !sheet.on ? insets.top : 0, paddingBottom: bottom ? insets.bottom : 0 }}
    >
      <SheetOffsetContext.Provider value={sheet.unreported}>{children}</SheetOffsetContext.Provider>
    </View>
  );
}
