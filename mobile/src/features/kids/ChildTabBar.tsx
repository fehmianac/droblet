import type { BottomTabBarProps } from 'expo-router/js-tabs';
import { Gift, Layers, LibraryBig, Shirt, Users, type LucideIcon } from 'lucide-react-native';
import { useTranslation } from 'react-i18next';
import { Pressable, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { Icon } from '@/components/ui/Icon';
import { Text } from '@/components/ui/Text';
import { sizes } from '@/theme/tokens';

type ChildTab = 'index' | 'collection' | 'outfit' | 'friends' | 'wishes';

const TABS: Record<ChildTab, { icon: LucideIcon; label: `kids.tabs.${'closet' | 'collection' | 'outfit' | 'friends' | 'wishes'}` }> = {
  index: { icon: Shirt, label: 'kids.tabs.closet' },
  collection: { icon: LibraryBig, label: 'kids.tabs.collection' },
  outfit: { icon: Layers, label: 'kids.tabs.outfit' },
  friends: { icon: Users, label: 'kids.tabs.friends' },
  wishes: { icon: Gift, label: 'kids.tabs.wishes' },
};

/** Canvas CocukDolap: the child mode's own bar — Dolabım · Koleksiyonum · Kombinim · Arkadaşlarım · İsteklerim. */
export function ChildTabBar({ state, emitter, navigateToTab }: BottomTabBarProps) {
  const { t } = useTranslation();
  const insets = useSafeAreaInsets();
  return (
    <View
      testID="kids-tab-bar"
      accessibilityRole="tablist"
      className="flex-row items-start justify-around border-t border-line bg-paper pt-2"
      style={{ height: Math.max(sizes.tabBar, 56 + insets.bottom) }}
    >
      {state.routes.map((route, index) => {
        const tab = TABS[route.name as ChildTab];
        if (!tab) return null;
        const focused = state.index === index;
        return (
          <Pressable
            key={route.key}
            testID={`kids-tab-${route.name}`}
            accessibilityRole="tab"
            accessibilityState={{ selected: focused }}
            accessibilityLabel={t(tab.label)}
            onPress={() => {
              const event = emitter.emit({ type: 'tabPress', target: route.key, canPreventDefault: true });
              if (!focused && !event.defaultPrevented) navigateToTab(route.key);
            }}
            className="w-[68px] items-center gap-1"
          >
            <Icon icon={tab.icon} size={22} tone={focused ? 'ink' : 'muted'} />
            <Text variant={focused ? 'tabActive' : 'tab'} tone={focused ? 'ink' : 'muted'} numberOfLines={1}>
              {t(tab.label)}
            </Text>
          </Pressable>
        );
      })}
    </View>
  );
}
