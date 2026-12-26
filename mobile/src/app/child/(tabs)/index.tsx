import { router } from 'expo-router';
import { Camera, ChevronRight, Heart, Images, PencilLine, Plus, Store, type LucideIcon } from 'lucide-react-native';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';

import { KID_FILTERS, KID_OCCASIONS, type KidFilter, type KidItem, type KidOccasion } from '@/api/contracts/kids';
import { TabBarSpacer, useTabBarOverlap } from '@/components/navigation/tabBarOverlap';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Chip, ChipRow } from '@/components/ui/Chip';
import { GlassSurface, useLiquidGlass } from '@/components/ui/GlassSurface';
import { Icon } from '@/components/ui/Icon';
import { Screen } from '@/components/ui/Screen';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { toast } from '@/components/ui/toast';
import { useKidItems, useStartKidItem } from '@/features/kids/api';
import { ChildHeader, KidImage, useKidLine } from '@/features/kids/parts';
import { useChildMode } from '@/features/kids/useChildMode';
import { deleteLocalPhoto } from '@/features/photos/preparePhoto';
import { usePhotoPicker } from '@/features/photos/usePhotoPicker';
import { ulid } from '@/lib/ids';

/** An item photo is read for the item only: 1600 px on the long edge is plenty. */
const KID_PHOTO_EDGE = 1600;

const matches = (item: KidItem, filter: KidFilter) =>
  filter === 'all' ? true : filter === 'wear' ? item.category === 'clothing' || item.category === 'shoes' : item.category === filter;

function ItemCard({ item }: { item: KidItem }) {
  const { t } = useTranslation();
  const line = useKidLine();
  return (
    <Pressable
      testID={`kids-item-${item.id}`}
      onPress={() => router.push({ pathname: '/child/item/[id]', params: { id: item.id } })}
      accessibilityRole="button"
      accessibilityLabel={item.name ?? ''}
      className="w-[48%] gap-1.5 active:opacity-80"
    >
      <View>
        <KidImage item={item} className="h-[150px] w-full rounded-[14px]" />
        {item.shared ? (
          <View className="absolute left-2 top-2 rounded-pill bg-paper px-2 py-0.5">
            <Text variant="tag">{t('kids.closet.shared')}</Text>
          </View>
        ) : null}
        {item.hearts > 0 ? (
          <View className="absolute right-2 top-2 flex-row items-center gap-1 rounded-pill bg-paper px-2 py-0.5">
            <Icon icon={Heart} size={12} filled tone="accent" />
            <Text variant="tag">{item.hearts}</Text>
          </View>
        ) : null}
      </View>
      <Text variant="bodyMedium" numberOfLines={1}>
        {item.name ?? item.brand ?? ''}
      </Text>
      <Text variant="caption" tone="muted" numberOfLines={1}>
        {line(item)}
      </Text>
    </Pressable>
  );
}

function AddRow({ icon, label, hint, onPress, testID }: { icon: LucideIcon; label: string; hint: string; onPress: () => void; testID: string }) {
  return (
    <Pressable testID={testID} onPress={onPress} accessibilityRole="button" className="min-h-[56px] flex-row items-center gap-3 border-t border-line py-2 active:opacity-70">
      <Icon icon={icon} size={22} />
      <View className="flex-1">
        <Text variant="bodyMedium">{label}</Text>
        <Text variant="caption" tone="muted">
          {hint}
        </Text>
      </View>
      <Icon icon={ChevronRight} size={16} />
    </Pressable>
  );
}

/**
 * Canvas CocukDolap + CocukEkle (request 2026-12-23 §1): the child's own closet in its seven parts, shared pieces marked,
 * clothing by occasion; "Ekle" opens the four ways in — photo, library, catalog, by hand. Clothing never leaves the
 * closet; price is never shown.
 */
export default function ChildClosetScreen() {
  const { t } = useTranslation();
  const glass = useLiquidGlass();
  const tabBarOverlap = useTabBarOverlap('child');
  const mode = useChildMode();
  const childId = mode?.childId ?? '';
  const query = useKidItems(childId);
  const start = useStartKidItem(childId);
  const [filter, setFilter] = useState<KidFilter>('all');
  const [occasion, setOccasion] = useState<KidOccasion | null>(null);
  const [adding, setAdding] = useState(false);
  const picker = usePhotoPicker({
    maxEdge: KID_PHOTO_EDGE,
    onPicked: ([photo]) => {
      if (!photo) return;
      start.mutate(
        { localUri: photo.localUri },
        {
          onSuccess: (draft) => {
            deleteLocalPhoto(photo.localUri);
            router.push({ pathname: '/child/form', params: { id: draft.id } });
          },
          onError: () => toast.error(t('kids.add.uploadFailed')),
        },
      );
    },
    onError: () => toast.error(t('kids.add.uploadFailed')),
  });
  if (!mode) return null;

  const go = (action: () => void) => {
    setAdding(false);
    action();
  };

  return (
    <Screen bottom={false}>
      <ScreenState query={query} error={{ message: t('kids.closet.loadFailed') }}>
        {(items) => {
          const shown = items.filter((i) => matches(i, filter) && (filter !== 'wear' || !occasion || i.occasions.includes(occasion)));
          const subtitle =
            filter === 'wear'
              ? t('kids.closet.wearCount', { count: shown.length })
              : t('kids.closet.count', { count: items.length, shared: items.filter((i) => i.shared).length });
          return (
            <ScrollView contentContainerClassName="gap-3 pb-28" stickyHeaderIndices={[0]}>
              <View className="bg-cream">
                <ChildHeader mode={mode} subtitle={subtitle} />
                <ChipRow>
                  {KID_FILTERS.map((f) => (
                    <Chip
                      key={f}
                      testID={`kids-filter-${f}`}
                      label={t(`kids.filter.${f}`)}
                      selected={filter === f}
                      onPress={() => {
                        setFilter(f);
                        setOccasion(null);
                      }}
                    />
                  ))}
                </ChipRow>
                {filter === 'wear' ? (
                  <ChipRow>
                    {KID_OCCASIONS.map((o) => (
                      <Chip key={o} testID={`kids-occasion-${o}`} label={t(`kids.occasion.${o}`)} selected={occasion === o} onPress={() => setOccasion(occasion === o ? null : o)} />
                    ))}
                  </ChipRow>
                ) : null}
              </View>
              {filter === 'wear' ? (
                <Text variant="caption" tone="muted" className="px-gutter">
                  {t('kids.closet.wearPrivate')}
                </Text>
              ) : null}
              {shown.length === 0 ? (
                <Text variant="body" tone="muted" className="px-gutter py-6 text-center" testID="kids-closet-empty">
                  {items.length === 0 ? t('kids.closet.empty') : t('kids.closet.emptyFilter')}
                </Text>
              ) : (
                <View className="flex-row flex-wrap justify-between gap-y-4 px-gutter">
                  {shown.map((item) => (
                    <ItemCard key={item.id} item={item} />
                  ))}
                </View>
              )}
              <TabBarSpacer bar="child" />
            </ScrollView>
          );
        }}
      </ScreenState>
      <Pressable
        testID="kids-add"
        onPress={() => setAdding(true)}
        accessibilityRole="button"
        accessibilityLabel={t('kids.closet.add')}
        className={`absolute bottom-4 right-gutter h-12 flex-row items-center gap-1.5 rounded-pill px-5 active:opacity-80 ${glass ? 'shadow-lg' : 'bg-ink'}`}
        // On glass the menu floats over the screen: the button keeps its 16 above the menu (canvas GlassYuzenButon).
        style={glass ? { bottom: 16 + tabBarOverlap } : undefined}
      >
        {glass ? <GlassSurface glass tone="ink" interactive pointerEvents="none" className="rounded-pill" style={StyleSheet.absoluteFill} /> : null}
        <Icon icon={Plus} size={18} tone="cream" />
        <Text variant="button" tone="cream">
          {t('kids.closet.add')}
        </Text>
      </Pressable>
      <BottomSheet visible={adding} onClose={() => setAdding(false)} title={t('kids.add.title')}>
        <View>
          <AddRow testID="kids-add-camera" icon={Camera} label={t('kids.add.takePhoto')} hint={t('kids.add.takePhotoHint')} onPress={() => go(picker.takePhoto)} />
          <AddRow testID="kids-add-library" icon={Images} label={t('kids.add.library')} hint={t('kids.add.libraryHint')} onPress={() => go(() => picker.chooseFromLibrary(1))} />
          <AddRow testID="kids-add-catalog" icon={Store} label={t('kids.add.catalog')} hint={t('kids.add.catalogHint')} onPress={() => go(() => router.push('/child/catalog'))} />
          <AddRow
            testID="kids-add-manual"
            icon={PencilLine}
            label={t('kids.add.manual')}
            hint={t('kids.add.manualHint')}
            onPress={() => go(() => router.push({ pathname: '/child/form', params: { id: ulid(), isNew: '1' } }))}
          />
          <Text variant="caption" tone="muted" className="pt-3">
            {t('kids.add.photoRule')}
          </Text>
        </View>
      </BottomSheet>
      {picker.sheet}
    </Screen>
  );
}
