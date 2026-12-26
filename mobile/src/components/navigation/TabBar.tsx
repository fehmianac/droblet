import { router } from 'expo-router';
import type { BottomTabBarProps } from 'expo-router/js-tabs';
import { Compass, Sparkles, User, type LucideIcon } from 'lucide-react-native';
import { useTranslation } from 'react-i18next';
import { Pressable, StyleSheet, View, type ViewStyle } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import Svg, { Path } from 'react-native-svg';

import { GlassSurface, useLiquidGlass } from '@/components/ui/GlassSurface';
import { Icon } from '@/components/ui/Icon';
import { Text } from '@/components/ui/Text';
import { glassTones, sizes } from '@/theme/tokens';
import { useThemeColors } from '@/theme/useThemeColors';

import { glassBarBottom, tabBarHeight } from './tabBarOverlap';
import { useTabBarHidden } from './tabBarVisibility';

export type TabName = 'index' | 'wardrobe' | 'stylist' | 'discover' | 'profile';

type LabelKey = `tabs.${'feed' | 'wardrobe' | 'stylist' | 'discover' | 'profile'}`;

const ORDER: TabName[] = ['index', 'wardrobe', 'stylist', 'discover', 'profile'];

const TABS: Record<
  TabName,
  { icon: LucideIcon | 'hanger' | 'home'; labelKey: LabelKey; href: '/' | '/wardrobe' | '/stylist' | '/discover' | '/profile' }
> = {
  index: { icon: 'home', labelKey: 'tabs.feed', href: '/' },
  wardrobe: { icon: 'hanger', labelKey: 'tabs.wardrobe', href: '/wardrobe' },
  stylist: { icon: Sparkles, labelKey: 'tabs.stylist', href: '/stylist' },
  discover: { icon: Compass, labelKey: 'tabs.discover', href: '/discover' },
  profile: { icon: User, labelKey: 'tabs.profile', href: '/profile' },
};

function isTab(name: string): name is TabName {
  return name in TABS;
}

/** The Gardırop glyph is the brand's hanger, drawn exactly as on the canvas tab bar (Lucide has no hanger). */
function HangerIcon({ color }: { color: string }) {
  return (
    <Svg width={sizes.icon} height={sizes.icon} viewBox="0 0 24 24" fill="none" accessible={false}>
      <Path
        d="M10 6.5a2 2 0 1 1 2.6 1.9c-.4.2-.6.6-.6 1V10.5"
        stroke={color}
        strokeWidth={sizes.iconStroke}
        strokeLinecap="round"
        strokeLinejoin="round"
      />
      <Path
        d="M12 10.5 3.4 17.4c-.6.5-.3 1.6.5 1.6h16.2c.8 0 1.1-1.1.5-1.6z"
        stroke={color}
        strokeWidth={sizes.iconStroke}
        strokeLinecap="round"
        strokeLinejoin="round"
      />
    </Svg>
  );
}

/** The Akış glyph as on the canvas 06″ tab bar: the house, filled while the tab is active. */
function HomeIcon({ color, filled }: { color: string; filled: boolean }) {
  return (
    <Svg width={sizes.icon} height={sizes.icon} viewBox="0 0 24 24" fill="none" accessible={false}>
      <Path
        d="M3 10.5 12 3l9 7.5V21h-6v-6H9v6H3z"
        fill={filled ? color : 'none'}
        stroke={color}
        strokeWidth={sizes.iconStroke}
        strokeLinecap="round"
        strokeLinejoin="round"
      />
    </Svg>
  );
}

type BarProps = {
  /** The highlighted tab; `null` highlights none (the Stilist button carries its own selected state). */
  active: TabName | null;
  onPress: (tab: TabName) => void;
};

/**
 * The bar itself (canvas `.tabbar`): 86 high including the bottom safe area, paper, top hairline, content
 * starts 8 below the edge. Four 64-wide tabs (22 icon, 10.5 label; active = ink, semibold) around the
 * Stilist button — a 56 ink circle raised 18 above the bar with a soft shadow. The canvas draws NO text
 * under that button (`<a class="fab" aria-label="Stilist">` holds only the glyph); a label there would sit
 * under the raised circle and be half covered, so the name is carried by the accessibility label only.
 *
 * iOS 26+ with Liquid Glass (canvas `GlassAltMenu`): a floating capsule instead — see `GlassTabBar`. Everywhere else
 * (`useLiquidGlass` false) the bar is exactly the paper one.
 */
export function TabBarView(props: BarProps) {
  return useLiquidGlass() ? <GlassTabBar {...props} /> : <PaperTabBar {...props} />;
}

function TabGlyph({ name, focused }: { name: TabName; focused: boolean }) {
  const colors = useThemeColors();
  const { icon } = TABS[name];
  const tone = focused ? 'ink' : 'muted';
  if (icon === 'hanger') return <HangerIcon color={colors[tone]} />;
  if (icon === 'home') return <HomeIcon color={colors[tone]} filled={focused} />;
  return <Icon icon={icon} tone={tone} />;
}

/** One labelled tab; the bars differ only in its box (`className` / `style`). */
function TabButton({
  name,
  focused,
  onPress,
  className,
  style,
}: {
  name: TabName;
  focused: boolean;
  onPress: BarProps['onPress'];
  className: string;
  style?: ViewStyle;
}) {
  const { t } = useTranslation();
  const label = t(TABS[name].labelKey);
  return (
    <Pressable
      testID={`tab.${name === 'index' ? 'feed' : name}`}
      onPress={() => onPress(name)}
      accessibilityRole="tab"
      accessibilityLabel={label}
      accessibilityState={{ selected: focused }}
      hitSlop={{ top: 8, bottom: 8 }}
      className={className}
      style={style}
    >
      <TabGlyph name={name} focused={focused} />
      <Text variant={focused ? 'tabActive' : 'tab'} tone={focused ? 'ink' : 'muted'} numberOfLines={1}>
        {label}
      </Text>
    </Pressable>
  );
}

function PaperTabBar({ active, onPress }: BarProps) {
  const { t } = useTranslation();
  const insets = useSafeAreaInsets();
  return (
    <View
      testID="tab-bar"
      accessibilityRole="tablist"
      className="flex-row items-start justify-around border-t border-line bg-paper pt-2"
      style={{ height: tabBarHeight(insets.bottom) }}
    >
      {ORDER.map((name) =>
        name === 'stylist' ? (
          <Pressable
            key={name}
            testID="tab.stylist"
            onPress={() => onPress(name)}
            accessibilityRole="tab"
            accessibilityLabel={t(TABS.stylist.labelKey)}
            accessibilityState={{ selected: active === name }}
            hitSlop={4}
            className="h-tab-center w-tab-center items-center justify-center rounded-pill bg-ink shadow-lg active:opacity-85"
            style={{ marginTop: -sizes.tabBarCenterRaise }}
          >
            <Icon icon={Sparkles} tone="cream" size={24} />
          </Pressable>
        ) : (
          <TabButton key={name} name={name} focused={active === name} onPress={onPress} className="w-16 items-center gap-[3px] pt-1" />
        ),
      )}
    </View>
  );
}

/**
 * iOS 26+ Liquid Glass (canvas `GlassAltMenu`, owner decision 2026-12-25 "Yüzen kapsül + ayrı Stilist"): the four tabs
 * in one floating light-glass capsule (64 high, 16 from the edges, 30 from the bottom), the selected one on a faint ink
 * pill, and Stilist as a separate 64 ink-glass circle beside it, level with the capsule. The content runs under and
 * around both (lists end with `TabBarSpacer`); touches beside them reach the content.
 */
function GlassTabBar({ active, onPress }: BarProps) {
  const { t } = useTranslation();
  const insets = useSafeAreaInsets();
  const radius = sizes.glassBar / 2;
  return (
    <View
      testID="tab-bar"
      accessibilityRole="tablist"
      pointerEvents="box-none"
      className="flex-row items-center"
      style={{
        position: 'absolute',
        left: sizes.glassBarInset,
        right: sizes.glassBarInset,
        bottom: glassBarBottom(insets.bottom),
        height: sizes.glassBar,
        gap: sizes.glassBarGap,
      }}
    >
      <View
        testID="tab-bar.capsule"
        className="flex-1 flex-row items-center px-1.5"
        style={{ height: sizes.glassBar, borderRadius: radius, boxShadow: glassTones.capsuleShadow }}
      >
        <GlassSurface glass testID="tab-bar.glass" pointerEvents="none" className="rounded-pill" style={StyleSheet.absoluteFill} />
        {ORDER.filter((name) => name !== 'stylist').map((name) => (
          <TabButton
            key={name}
            name={name}
            focused={active === name}
            onPress={onPress}
            className="min-w-0 flex-1 items-center justify-center gap-[3px] rounded-pill active:opacity-70"
            style={{ height: sizes.glassTab, backgroundColor: active === name ? glassTones.selected : undefined }}
          />
        ))}
      </View>
      <Pressable
        testID="tab.stylist"
        onPress={() => onPress('stylist')}
        accessibilityRole="tab"
        accessibilityLabel={t(TABS.stylist.labelKey)}
        accessibilityState={{ selected: active === 'stylist' }}
        className="items-center justify-center active:opacity-85"
        style={{ width: sizes.glassBar, height: sizes.glassBar, borderRadius: radius, boxShadow: glassTones.inkShadow }}
      >
        <GlassSurface
          glass
          tone="ink"
          interactive
          testID="tab.stylist.glass"
          pointerEvents="none"
          className="rounded-pill"
          style={StyleSheet.absoluteFill}
        />
        <Icon icon={Sparkles} tone="cream" size={26} />
      </Pressable>
    </View>
  );
}

/** Tab bar of the five tab roots (rendered by the Tabs navigator). */
export function TabBar({ state, emitter, navigateToTab }: BottomTabBarProps) {
  // A tab root may own the bottom edge for a while (10 Gardırop multi-select: the selection bar replaces the menu).
  const hidden = useTabBarHidden();
  const current = state.routes[state.index]?.name;
  const active = current && isTab(current) ? current : null;
  if (hidden) return null;
  return (
    <TabBarView
      active={active}
      onPress={(name) => {
        const route = state.routes.find((r) => r.name === name);
        if (!route) return;
        const event = emitter.emit({ type: 'tabPress', target: route.key, canPreventDefault: true });
        if (active !== name && !event.defaultPrevented) navigateToTab(route.key);
      }}
    />
  );
}

/**
 * The same bar on the list screens that live outside the tab navigator but keep the bottom menu on the
 * canvas: Bugün (`/today`), 07 Haftalık plan and 09 Takvim (Akış), 21 Stil mağazası, 25 Arkadaş akışı and 27 Dolapları
 * keşfet (Keşfet), 24b İzleme listem (Profil). `owner` is the tab the list belongs to; it stays highlighted.
 * Detail, create and checkout screens never render this — they use `BottomActionBar`.
 */
export function ListTabBar({ owner }: { owner: Exclude<TabName, 'stylist'> }) {
  return (
    <TabBarView
      active={owner}
      onPress={(name) => {
        // Back to the tab navigator: drop the list from the stack, then show the chosen tab.
        router.dismissTo(TABS[name].href);
      }}
    />
  );
}
