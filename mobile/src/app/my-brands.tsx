import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ScrollView, TextInput, View } from 'react-native';

import type { Brand } from '@/api/contracts/store';
import { Chip } from '@/components/ui/Chip';
import { Screen } from '@/components/ui/Screen';
import { ScreenHeader } from '@/components/ui/ScreenHeader';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { BrandAvatar } from '@/features/brands/BrandAvatar';
import { followedBrands, matchesBrand } from '@/features/brands/logic';
import { useSetBrandFollow } from '@/features/store/mutations';
import { useBrandFollows, useBrands } from '@/features/store/queries';
import { useThemeColors } from '@/theme/useThemeColors';

function BrandRow({ brand, followed, onToggle }: { brand: Brand; followed: boolean; onToggle: () => void }) {
  const { t } = useTranslation();
  return (
    <View className={`flex-row items-center gap-3 ${followed ? 'rounded-card border border-feed-line bg-paper px-2.5 py-2' : 'border-b border-feed-line py-1.5'}`}>
      <BrandAvatar name={brand.name} logoUrl={brand.logoUrl} />
      <View className="flex-1 gap-px">
        <Text variant="bodyMedium" numberOfLines={1}>
          {brand.name}
        </Text>
        {followed ? (
          <Text variant="caption" tone="muted">
            {t('brands.meta')}
          </Text>
        ) : null}
      </View>
      <Chip
        label={t(followed ? 'brands.following' : 'brands.follow')}
        selected={followed}
        onPress={onToggle}
        accessibilityLabel={t(followed ? 'brands.unfollowA11y' : 'brands.followA11y', { brand: brand.name })}
        testID={`brands.toggle.${brand.id}`}
      />
    </View>
  );
}

/**
 * Profil › Markalarım (canvas 28c, request 2026-12-23 §2): the followed brands first, then every brand listed to the
 * user's segment with a search. Following ranks a brand's content first; nothing is hidden.
 */
export default function MyBrandsScreen() {
  const { t } = useTranslation();
  const colors = useThemeColors();
  const brands = useBrands();
  const follows = useBrandFollows();
  const setFollow = useSetBrandFollow();
  const [query, setQuery] = useState('');

  return (
    <Screen bottom>
      <ScreenHeader title={t('brands.title')} leading="back" />
      <ScreenState query={brands} isEmpty={() => false}>
        {(list) => {
          const ids = follows.data?.brandIds ?? list.filter((b) => b.followed).map((b) => b.id);
          const mine = followedBrands(list, ids);
          const others = list.filter((b) => !ids.includes(b.id) && matchesBrand(b, query));
          return (
            <ScrollView contentContainerClassName="gap-5 px-5 pb-10 pt-2" keyboardShouldPersistTaps="handled">
              <Text variant="body" tone="muted">
                {t('brands.intro')}
              </Text>
              <View className="gap-2.5" testID="brands.followed">
                <Text variant="eyebrow">{t('brands.followedEyebrow', { count: mine.length })}</Text>
                {mine.length === 0 ? (
                  <View className="rounded-card border border-feed-line bg-paper p-3.5">
                    <Text variant="caption" tone="muted">
                      {t('brands.none')}
                    </Text>
                  </View>
                ) : (
                  mine.map((b) => <BrandRow key={b.id} brand={b} followed onToggle={() => setFollow(b.id, false, b.name)} />)
                )}
              </View>
              <View className="gap-2.5">
                <Text variant="eyebrow">{t('brands.allEyebrow')}</Text>
                <TextInput
                  value={query}
                  onChangeText={setQuery}
                  placeholder={t('brands.search')}
                  placeholderTextColor={colors.muted}
                  accessibilityLabel={t('brands.search')}
                  autoCorrect={false}
                  returnKeyType="search"
                  testID="brands.search"
                  className="h-11 rounded-card border border-line bg-paper px-3.5 font-sans text-[15px] text-ink"
                />
                {others.map((b) => (
                  <BrandRow key={b.id} brand={b} followed={false} onToggle={() => setFollow(b.id, true, b.name)} />
                ))}
                {others.length === 0 && query.trim().length > 0 ? (
                  <Text variant="caption" tone="muted">
                    {t('brands.noMatch')}
                  </Text>
                ) : null}
              </View>
              <Text variant="caption" tone="muted" className="text-center">
                {t('brands.segmentNote')}
              </Text>
            </ScrollView>
          );
        }}
      </ScreenState>
    </Screen>
  );
}
