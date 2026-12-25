import { router } from 'expo-router';
import { Plus } from 'lucide-react-native';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { FlatList, Pressable, RefreshControl, View } from 'react-native';

import { TabBarSpacer } from '@/components/navigation/tabBarOverlap';
import { BEAUTY_TYPES, type BeautyItem } from '@/api/contracts/beauty';
import { Chip, ChipRow } from '@/components/ui/Chip';
import { IconButton } from '@/components/ui/IconButton';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { useBeautyItems } from '@/features/beauty/api';
import { BeautyImage, ShadeDot, type BeautyFilter } from '@/features/beauty/parts';
import { padToColumns } from '@/features/wardrobe/parts';
import { WardrobeHeader } from '@/features/wardrobe/WardrobeHeader';
import { toDisplayUpper } from '@/lib/upper';
import { useAppLanguage } from '@/i18n/useAppLanguage';
import { useIsOnline } from '@/sync/network';
import { useThemeColors } from '@/theme/useThemeColors';

function BeautyTile({ item }: { item: BeautyItem }) {
  const { t } = useTranslation();
  const language = useAppLanguage();
  const name = item.name ?? item.brand ?? '';
  return (
    <Pressable
      onPress={() => router.push({ pathname: '/beauty/[id]', params: { id: item.id } })}
      accessibilityRole="button"
      accessibilityLabel={[item.brand, name, item.shadeName].filter(Boolean).join(', ')}
      className="flex-1 gap-1 active:opacity-80"
      testID={`beauty-tile-${item.id}`}
    >
      <View>
        <BeautyImage item={item} className="h-[118px] w-full rounded-[12px]" />
        <View className="absolute bottom-2 left-2">
          <ShadeDot hex={item.shadeHex} />
        </View>
      </View>
      {item.brand ? (
        <Text variant="eyebrow" className="text-[10px]" numberOfLines={1}>
          {toDisplayUpper(item.brand, language)}
        </Text>
      ) : null}
      <Text variant="caption" tone="ink" numberOfLines={2}>
        {item.shadeName ? t('beauty.tileName', { name, shade: item.shadeName }) : name}
      </Text>
    </Pressable>
  );
}

/**
 * 10g Gardırop › Güzellik (request 2026-12-23 §4): the beauty bag by type. Never mixed into outfits, looks or trips.
 */
export default function BeautyBagScreen() {
  const { t } = useTranslation();
  const colors = useThemeColors();
  const online = useIsOnline();
  const query = useBeautyItems();
  const [filter, setFilter] = useState<BeautyFilter>('all');
  const count = query.data?.length;

  return (
    <View className="flex-1">
      <WardrobeHeader
        current="beauty"
        eyebrow={t('beauty.eyebrow')}
        title={count === undefined ? undefined : t('beauty.count', { count })}
        titleLoading={query.isPending}
        actions={
          <IconButton
            icon={Plus}
            variant="filled"
            onPress={() => router.push('/beauty/add')}
            disabled={!online}
            accessibilityLabel={t(online ? 'beauty.add' : 'items.addOffline')}
            testID="beauty-add"
          />
        }
      />
      <ScreenState query={query}>
        {(items) => {
          const visible = filter === 'all' ? items : items.filter((i) => i.type === filter);
          return (
            <FlatList
              ListFooterComponent={<TabBarSpacer />}
              data={padToColumns(visible)}
              keyExtractor={(item, index) => item?.id ?? `pad-${index}`}
              numColumns={3}
              columnWrapperClassName="gap-2.5 px-gutter"
              contentContainerClassName="gap-3 pb-8"
              ListHeaderComponent={
                <View className="gap-2 pb-1">
                  <ChipRow>
                    <Chip label={t('beauty.all')} selected={filter === 'all'} onPress={() => setFilter('all')} testID="beauty-filter-all" />
                    {BEAUTY_TYPES.map((type) => (
                      <Chip key={type} label={t(`beauty.type.${type}`)} selected={filter === type} onPress={() => setFilter(type)} testID={`beauty-filter-${type}`} />
                    ))}
                  </ChipRow>
                  <Text variant="caption" tone="muted" className="px-gutter">
                    {t('beauty.apart')}
                  </Text>
                </View>
              }
              ListEmptyComponent={
                <View className="items-center gap-2 px-gutter py-10" accessibilityLiveRegion="polite" testID="beauty-empty">
                  <Text variant="title" className="text-center">
                    {t(items.length === 0 ? 'beauty.emptyTitle' : 'beauty.noResults')}
                  </Text>
                  {items.length === 0 ? (
                    <Text variant="body" tone="muted" className="text-center">
                      {t('beauty.emptyBody')}
                    </Text>
                  ) : null}
                </View>
              }
              refreshControl={<RefreshControl refreshing={query.isRefetching} onRefresh={() => void query.refetch()} tintColor={colors.muted} />}
              renderItem={({ item }: { item: BeautyItem | null }) => (item ? <BeautyTile item={item} /> : <View className="flex-1" />)}
            />
          );
        }}
      </ScreenState>
    </View>
  );
}
