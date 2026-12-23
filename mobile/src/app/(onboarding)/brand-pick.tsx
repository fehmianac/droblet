import { router } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Pressable, ScrollView, TextInput, View } from 'react-native';
import { Check } from 'lucide-react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { track } from '@/analytics/track';
import { StepHeader } from '@/components/auth/StepHeader';
import { Badge } from '@/components/ui/Bits';
import { Button } from '@/components/ui/Button';
import { Icon } from '@/components/ui/Icon';
import { Screen } from '@/components/ui/Screen';
import { Text } from '@/components/ui/Text';
import { BrandAvatar } from '@/features/brands/BrandAvatar';
import { matchesBrand } from '@/features/brands/logic';
import { useSetBrandFollows } from '@/features/store/mutations';
import { useBrands } from '@/features/store/queries';
import { useThemeColors } from '@/theme/useThemeColors';

/**
 * 03b Markaların (2/5, canvas OnbMarkalar, request 2026-12-23 §2.1): the brands the user loves, optional. The choice
 * only ranks: the followed brands' edits and stories come first, nothing is hidden. "Atla" / "Şimdilik geç" write
 * nothing; Profil › Markalarım changes the list later. The list is the brands of the user's segment (server-side).
 */
export default function BrandPickScreen() {
  const { t } = useTranslation();
  const insets = useSafeAreaInsets();
  const colors = useThemeColors();
  const brands = useBrands();
  const save = useSetBrandFollows();
  const [picked, setPicked] = useState<string[] | null>(null);
  const [query, setQuery] = useState('');

  const list = brands.data ?? [];
  const selected = picked ?? list.filter((b) => b.followed).map((b) => b.id);
  const shown = list.filter((b) => matchesBrand(b, query));

  const toggle = (id: string) => setPicked(selected.includes(id) ? selected.filter((x) => x !== id) : [...selected, id]);
  const next = () => router.push('/consents');
  const submit = () => {
    if (picked !== null) save(selected);
    track('signup_step', { step: 'brands', count: selected.length });
    next();
  };
  const skip = () => {
    track('signup_step', { step: 'brands', skipped: true });
    next();
  };

  return (
    <Screen>
      <StepHeader step={2} total={5} onSkip={skip} skipTestID="brandPick.skip" />
      <ScrollView className="flex-1" contentContainerClassName="gap-5 px-6 pb-6 pt-6" keyboardShouldPersistTaps="handled">
        <View className="gap-2.5">
          <Text variant="display">{t('brands.onb.title')}</Text>
          <Text variant="body" tone="muted">
            {t('brands.onb.body')}
          </Text>
        </View>
        <TextInput
          value={query}
          onChangeText={setQuery}
          placeholder={t('brands.search')}
          placeholderTextColor={colors.muted}
          accessibilityLabel={t('brands.search')}
          autoCorrect={false}
          testID="brandPick.search"
          className="h-[46px] rounded-card border border-line bg-paper px-3.5 font-sans text-[15px] text-ink"
        />
        <View className="flex-row items-center justify-between">
          <Text variant="eyebrow">{t('brands.onb.eyebrow')}</Text>
          <View accessibilityLiveRegion="polite">
            <Badge label={t('brands.onb.counter', { count: selected.length })} />
          </View>
        </View>
        <View className="flex-row flex-wrap gap-2" testID="brandPick.grid">
          {shown.map((b) => {
            const on = selected.includes(b.id);
            return (
              <Pressable
                key={b.id}
                onPress={() => toggle(b.id)}
                accessibilityRole="button"
                accessibilityState={{ selected: on }}
                accessibilityLabel={on ? t('brands.onb.selectedA11y', { brand: b.name }) : b.name}
                testID={`brandPick.brand.${b.id}`}
                className={`h-24 w-[31.5%] items-center justify-center gap-2 rounded-card border px-1.5 ${on ? 'border-ink bg-sand' : 'border-line bg-paper'}`}
              >
                <BrandAvatar name={b.name} logoUrl={b.logoUrl} large />
                <Text variant="caption" className="text-center font-sans-medium" numberOfLines={2}>
                  {b.name}
                </Text>
                {on ? (
                  <View className="absolute right-2 top-2 h-5 w-5 items-center justify-center rounded-pill bg-ink">
                    <Icon icon={Check} size={12} tone="cream" />
                  </View>
                ) : null}
              </Pressable>
            );
          })}
        </View>
      </ScrollView>
      <View className="gap-2 px-6 pt-2" style={{ paddingBottom: Math.max(insets.bottom, 16) + 8 }}>
        <Button testID="brandPick.continue" label={t(selected.length ? 'common.continue' : 'brands.onb.later')} onPress={selected.length ? submit : skip} />
        <Text variant="caption" tone="muted" className="text-center">
          {t('brands.segmentNote')}
        </Text>
      </View>
    </Screen>
  );
}
