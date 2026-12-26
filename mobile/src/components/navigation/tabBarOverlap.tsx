import { View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { useLiquidGlass } from '@/components/ui/GlassSurface';
import { sizes } from '@/theme/tokens';

import { useTabBarHidden } from './tabBarVisibility';

/** Height of the bottom menu (main and child mode): 86, or 56 + the home-indicator inset on taller phones. */
export function tabBarHeight(bottomInset: number): number {
  return Math.max(sizes.tabBar, 56 + bottomInset);
}

/**
 * Gap between the floating glass capsule and the screen's bottom edge (canvas `GlassAltMenu`: 30 with the 34
 * home-indicator inset); 16 on phones with a home button.
 */
export function glassBarBottom(bottomInset: number): number {
  return Math.max(sizes.glassBarInset, bottomInset - 4);
}

/** Which bottom menu the screen has: the main capsule, or the child mode's full-width bar. */
type Bar = 'main' | 'child';

/**
 * How much of the screen's bottom the menu covers. On glass the menu floats over the content (it scrolls under
 * it), so lists add this much room after their last row — for the capsule its top edge plus 16 of air; on paper
 * the menu takes its own strip: 0.
 */
export function useTabBarOverlap(bar: Bar = 'main'): number {
  const glass = useLiquidGlass();
  const hidden = useTabBarHidden();
  const insets = useSafeAreaInsets();
  if (!glass || hidden) return 0;
  if (bar === 'child') return tabBarHeight(insets.bottom);
  return glassBarBottom(insets.bottom) + sizes.glassBar + sizes.glassBarInset;
}

/**
 * The room after the last row of a list on a screen with the bottom menu, so nothing ends up under the glass.
 * Renders nothing on paper, where the menu does not overlap the content.
 */
export function TabBarSpacer({ bar = 'main' }: { bar?: Bar }) {
  const height = useTabBarOverlap(bar);
  if (!height) return null;
  return <View testID="tab-bar-spacer" style={{ height }} pointerEvents="none" accessible={false} importantForAccessibility="no" />;
}
