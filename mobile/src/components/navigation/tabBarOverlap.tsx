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
 * How much of the screen's bottom the menu covers. On glass the menu floats over the content (it scrolls under
 * it), so lists add this much room after their last row; on paper the menu takes its own strip: 0.
 */
export function useTabBarOverlap(): number {
  const glass = useLiquidGlass();
  const hidden = useTabBarHidden();
  const insets = useSafeAreaInsets();
  return glass && !hidden ? tabBarHeight(insets.bottom) : 0;
}

/**
 * The room after the last row of a list on a screen with the bottom menu, so nothing ends up under the glass.
 * Renders nothing on paper, where the menu does not overlap the content.
 */
export function TabBarSpacer() {
  const height = useTabBarOverlap();
  if (!height) return null;
  return <View testID="tab-bar-spacer" style={{ height }} pointerEvents="none" accessible={false} importantForAccessibility="no" />;
}
