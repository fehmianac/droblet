import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';

import { KID_FILTERS, type KidCategory, type KidFilter, type KidProduct } from '@/api/contracts/kids';
import { Chip, ChipRow } from '@/components/ui/Chip';
import { PlaceholderImage } from '@/components/ui/PlaceholderImage';
import { Screen } from '@/components/ui/Screen';
import { ScreenHeader } from '@/components/ui/ScreenHeader';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { TextField } from '@/components/ui/TextField';
import { toast } from '@/components/ui/toast';
import { useAddFromCatalog, useAddWish, useKidCatalog } from '@/features/kids/api';
import { KidImage } from '@/features/kids/parts';
import { useChildMode } from '@/features/kids/useChildMode';
import { useAppLanguage } from '@/i18n/useAppLanguage';
import { toDisplayUpper } from '@/lib/upper';

const categoryOf = (f: KidFilter): KidCategory | null => (f === 'all' ? null : f === 'wear' ? 'clothing' : f);

function ProductCard({ product, childId }: { product: KidProduct; childId: string }) {
  const { t } = useTranslation();
  const language = useAppLanguage();
  const add = useAddFromCatalog(childId);
  const wish = useAddWish(childId);
  return (
    <View className="w-[48%] gap-1.5" testID={`kids-product-${product.id}`}>
      {product.images[0] ? (
        <PlaceholderImage uri={product.images[0]} className="h-[150px] w-full rounded-[14px]" />
      ) : (
        <KidImage item={{ imageUrl: null, category: product.category, subtype: null }} className="h-[150px] w-full rounded-[14px]" />
      )}
      <Text variant="eyebrow">{product.brandName ? toDisplayUpper(product.brandName, language) : t('kids.catalog.unbranded')}</Text>
      <Text variant="bodyMedium" numberOfLines={2}>
        {product.series ? `${product.name} · ${product.series}` : product.name}
      </Text>
      <Chip
        label={product.owned ? t('kids.catalog.inCloset') : t('kids.catalog.addToCloset')}
        selected={product.owned}
        disabled={product.owned}
        testID={`kids-product-add-${product.id}`}
        onPress={() => add.mutate(product.id, { onSuccess: () => toast.success(t('kids.catalog.added')), onError: () => toast.error(t('kids.form.saveFailed')) })}
      />
      <Chip
        label={product.wished ? t('kids.catalog.inWish') : t('kids.catalog.addToWish')}
        selected={product.wished}
        disabled={product.wished || product.owned}
        testID={`kids-product-wish-${product.id}`}
        onPress={() => wish.mutate(product.id, { onSuccess: () => toast.success(t('kids.wishes.added')), onError: () => toast.error(t('kids.wishes.failed')) })}
      />
    </View>
  );
}

/** Canvas CocukKatalog: kids products only, newest first (never by price), no price, no link. */
export default function ChildCatalogScreen() {
  const { t } = useTranslation();
  const mode = useChildMode();
  const childId = mode?.childId ?? '';
  const [filter, setFilter] = useState<KidFilter>('all');
  const [q, setQ] = useState('');
  const query = useKidCatalog(childId, categoryOf(filter), q);
  return (
    <Screen>
      <ScreenHeader leading="back" title={t('kids.catalog.title')} />
      <View className="gap-2 px-gutter pb-2">
        <TextField testID="kids-catalog-search" label={t('kids.catalog.search')} value={q} onChangeText={setQ} returnKeyType="search" accessibilityHint={t('kids.catalog.search')} />
      </View>
      <View>
        <ChipRow>
          {KID_FILTERS.map((f) => (
            <Chip key={f} testID={`kids-catalog-filter-${f}`} label={t(`kids.filter.${f}`)} selected={filter === f} onPress={() => setFilter(f)} />
          ))}
        </ChipRow>
      </View>
      <ScreenState query={query}>
        {(page) => (
          <ScrollView contentContainerClassName="gap-3 pb-10">
            <View className="flex-row items-center justify-between px-gutter">
              <Text variant="caption" tone="muted">
                {t('kids.catalog.results', { count: page.total })}
              </Text>
              <Chip label={t('kids.catalog.newest')} selected disabled />
            </View>
            {page.items.length === 0 ? (
              <Text variant="body" tone="muted" className="px-gutter py-6 text-center">
                {t('kids.catalog.empty')}
              </Text>
            ) : (
              <View className="flex-row flex-wrap justify-between gap-y-5 px-gutter">
                {page.items.map((p) => (
                  <ProductCard key={p.id} product={p} childId={childId} />
                ))}
              </View>
            )}
          </ScrollView>
        )}
      </ScreenState>
    </Screen>
  );
}
