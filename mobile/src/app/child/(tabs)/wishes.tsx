import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';

import { TabBarSpacer } from '@/components/navigation/tabBarOverlap';
import { Badge } from '@/components/ui/Bits';
import { PlaceholderImage } from '@/components/ui/PlaceholderImage';
import { Screen } from '@/components/ui/Screen';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { useKidWishes } from '@/features/kids/api';
import { ChildHeader, KidImage } from '@/features/kids/parts';
import { useChildMode } from '@/features/kids/useChildMode';

/** Canvas CocukIstekler: everything the child wishes for goes to the parent, who does the buying. No price here. */
export default function ChildWishesScreen() {
  const { t } = useTranslation();
  const mode = useChildMode();
  const query = useKidWishes(mode?.childId ?? '');
  if (!mode) return null;
  return (
    <Screen bottom={false}>
      <ScreenState query={query}>
        {(wishes) => (
          <ScrollView contentContainerClassName="gap-3 pb-10">
            <ChildHeader mode={mode} subtitle={t('kids.wishes.intro')} />
            {wishes.length === 0 ? (
              <Text variant="body" tone="muted" className="px-gutter py-6 text-center">
                {t('kids.wishes.empty')}
              </Text>
            ) : (
              wishes.map((w) => (
                <View key={w.productId} className="mx-gutter flex-row items-center gap-3 rounded-card border border-line bg-paper p-3" testID={`kids-wish-${w.productId}`}>
                  {w.product?.images[0] ? (
                    <PlaceholderImage uri={w.product.images[0]} className="h-16 w-16 rounded-[10px]" />
                  ) : (
                    <KidImage item={{ imageUrl: null, category: w.product?.category ?? null, subtype: null }} className="h-16 w-16 rounded-[10px]" glyph={32} />
                  )}
                  <View className="flex-1 gap-0.5">
                    <Text variant="bodyMedium">{w.product?.name ?? ''}</Text>
                    <Text variant="caption" tone="muted">
                      {[w.product?.brandName, w.product?.series ?? (w.product ? t(`kids.categoryName.${w.product.category}`) : null)].filter(Boolean).join(' · ')}
                    </Text>
                  </View>
                  <Badge tone={w.status === 'bought' ? 'ink' : 'sand'} label={w.status === 'bought' ? t('kids.wishes.bought') : t('kids.wishes.sent')} />
                </View>
              ))
            )}
            <Text variant="caption" tone="muted" className="px-gutter">
              {t('kids.wishes.note')}
            </Text>
            <TabBarSpacer bar="child" />
          </ScrollView>
        )}
      </ScreenState>
    </Screen>
  );
}
