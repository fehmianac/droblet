import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';

import { TabBarSpacer } from '@/components/navigation/tabBarOverlap';
import type { KidShelf } from '@/api/contracts/kids';
import { ToggleRow } from '@/components/blocks/rows';
import { Chip } from '@/components/ui/Chip';
import { Screen } from '@/components/ui/Screen';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { toast } from '@/components/ui/toast';
import { useAddWish, useKidShelves, useSaveKidItem } from '@/features/kids/api';
import { ChildHeader, KidImage } from '@/features/kids/parts';
import { useChildMode } from '@/features/kids/useChildMode';
import { useAppLanguage } from '@/i18n/useAppLanguage';
import { suffixed } from '@/lib/trSuffix';

function Shelf({ shelf, childId }: { shelf: KidShelf; childId: string }) {
  const { t } = useTranslation();
  const language = useAppLanguage();
  const wish = useAddWish(childId);
  const save = useSaveKidItem(childId);
  const brand = shelf.brand ?? t('kids.collection.unbranded');
  const allShared = shelf.owned.length > 0 && shelf.owned.every((i) => i.shared);
  // "Rafı arkadaşlarıma göster": the shelf's pieces are shared (or not) one by one.
  const share = (on: boolean) =>
    shelf.owned
      .filter((i) => i.shared !== on)
      .forEach((i) =>
        save.mutate(
          {
            id: i.id,
            baseVersion: i.version,
            fields: { category: i.category, subtype: i.subtype, occasions: i.occasions, name: i.name, brand: i.brand, series: i.series, ageMin: i.ageMin, shared: on },
          },
          { onError: () => toast.error(t('kids.form.saveFailed')) },
        ),
      );
  return (
    <View className="mx-gutter gap-3 rounded-card border border-line bg-paper p-3.5" testID={`kids-shelf-${shelf.id}`}>
      <View className="gap-0.5">
        <Text variant="h3">{shelf.series ? t('kids.collection.seriesShelf', { brand }) : t('kids.collection.brandShelf', { brand })}</Text>
        {shelf.series ? (
          <>
            <Text variant="caption" tone="muted">
              {shelf.series}
            </Text>
            <Text variant="caption" tone="muted">
              {t('kids.collection.progress', { total: shelf.totalCount, owned: suffixed(shelf.ownedCount, 'possessive', language) })}
              {shelf.missing.length ? ` · ${t('kids.collection.missingCount', { count: shelf.missing.length })}` : ''}
            </Text>
          </>
        ) : (
          <Text variant="caption" tone="muted">
            {t('kids.collection.pieces', { count: shelf.ownedCount })}
          </Text>
        )}
      </View>
      <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerClassName="gap-2.5">
        {shelf.owned.map((i) => (
          <View key={i.id} className="w-[88px] gap-1">
            <KidImage item={i} className="h-[88px] w-[88px] rounded-[12px]" glyph={40} />
            <Text variant="caption" numberOfLines={1}>
              {i.name}
            </Text>
          </View>
        ))}
        {shelf.missing.map((m) => (
          <View key={m.productId} className="w-[88px] gap-1" testID={`kids-missing-${m.productId}`}>
            <View className="h-[88px] w-[88px] items-center justify-center rounded-[12px] border border-dashed border-line">
              <Text variant="tag" tone="muted">
                {t('kids.collection.missing')}
              </Text>
            </View>
            <Text variant="caption" numberOfLines={1}>
              {m.name}
            </Text>
            <Chip
              label={m.wished ? t('kids.collection.wished') : t('kids.collection.addWish')}
              selected={m.wished}
              disabled={m.wished}
              testID={`kids-missing-wish-${m.productId}`}
              onPress={() => wish.mutate(m.productId, { onSuccess: () => toast.success(t('kids.wishes.added')), onError: () => toast.error(t('kids.wishes.failed')) })}
            />
          </View>
        ))}
      </ScrollView>
      <View className="-mx-3.5 border-t border-line">
        <ToggleRow first label={t('kids.collection.share')} value={allShared} onChange={share} />
      </View>
    </View>
  );
}

/** Canvas CocukKoleksiyon: "Jellycat rafım", "Pop Mart serim" — a series' missing pieces marked, one tap to the wish list. */
export default function ChildCollectionScreen() {
  const { t } = useTranslation();
  const mode = useChildMode();
  const query = useKidShelves(mode?.childId ?? '');
  if (!mode) return null;
  return (
    <Screen bottom={false}>
      <ScreenState query={query}>
        {(shelves) => (
          <ScrollView contentContainerClassName="gap-4 pb-10">
            <ChildHeader mode={mode} subtitle={t('kids.collection.count', { shelves: shelves.length, count: shelves.reduce((n, s) => n + s.ownedCount, 0) })} />
            {shelves.length === 0 ? (
              <Text variant="body" tone="muted" className="px-gutter py-6 text-center">
                {t('kids.collection.empty')}
              </Text>
            ) : (
              shelves.map((s) => <Shelf key={s.id} shelf={s} childId={mode.childId} />)
            )}
            <TabBarSpacer bar="child" />
          </ScrollView>
        )}
      </ScreenState>
    </Screen>
  );
}
