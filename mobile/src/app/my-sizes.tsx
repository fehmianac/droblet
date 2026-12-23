import { router } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { SIZES, type BodyProfile, type Size } from '@/api/contracts';
import { useBodyProfile, useSaveBodyProfile } from '@/api/profile';
import { Button } from '@/components/ui/Button';
import { Chip, ChipWrap } from '@/components/ui/Chip';
import { KeyboardAvoider } from '@/components/ui/KeyboardAvoider';
import { Screen } from '@/components/ui/Screen';
import { ScreenHeader } from '@/components/ui/ScreenHeader';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { TextField } from '@/components/ui/TextField';
import { toast } from '@/components/ui/toast';
import { isBottomSize, isShoeSize, normalizeSize } from '@/features/profile/sizes';

function SizesForm({ profile }: { profile: BodyProfile | null }) {
  const { t } = useTranslation();
  const insets = useSafeAreaInsets();
  const save = useSaveBodyProfile();
  const [height, setHeight] = useState(profile ? String(profile.heightCm) : '');
  const [top, setTop] = useState<Size | null>(profile?.size ?? null);
  const [bottom, setBottom] = useState(profile?.bottomSize ?? '');
  const [shoe, setShoe] = useState(profile?.shoeSize?.replace('.', ',') ?? '');
  const [error, setError] = useState<string | null>(null);

  const submit = () => {
    const h = Number(height.replace(',', '.'));
    if (!profile && !(h >= 120 && h <= 220)) return setError(t('body.heightInvalid'));
    if (!top) return setError(t('body.sizeRequired'));
    if (bottom.trim() !== '' && !isBottomSize(bottom)) return setError(t('body.bottomSizeInvalid'));
    if (shoe.trim() !== '' && !isShoeSize(shoe)) return setError(t('body.shoeSizeInvalid'));
    save.save({
      // Height, weight and body type stay as they are; without a profile the height is asked here.
      ...(profile ?? { heightCm: Math.round(h), weightKg: null, baseVersion: 0 }),
      size: top,
      bottomSize: bottom.trim() === '' ? null : normalizeSize(bottom),
      shoeSize: shoe.trim() === '' ? null : normalizeSize(shoe),
    });
    toast.success(t('sizes.saved'));
    if (router.canGoBack()) router.back();
  };

  return (
    <KeyboardAvoider>
      <ScrollView contentContainerClassName="gap-5 px-6 pb-6 pt-2" keyboardShouldPersistTaps="handled">
        <Text variant="body" tone="muted">
          {t('sizes.body')}
        </Text>
        {profile ? null : (
          <TextField testID="sizes.height" label={t('body.height')} value={height} onChangeText={(v) => (setHeight(v), setError(null))} keyboardType="number-pad" maxLength={3} />
        )}
        <View className="gap-2">
          <Text variant="label">{t('sizePrompt.top')}</Text>
          <ChipWrap>
            {SIZES.map((s) => (
              <Chip key={s} testID={`sizes.top.${s}`} label={s} selected={top === s} onPress={() => (setTop(s), setError(null))} />
            ))}
          </ChipWrap>
        </View>
        <View className="flex-row gap-2.5">
          <View className="flex-1">
            <TextField
              testID="sizes.bottom"
              label={t('sizePrompt.bottom')}
              value={bottom}
              onChangeText={(v) => (setBottom(v), setError(null))}
              autoCapitalize="characters"
              maxLength={4}
              placeholder={t('body.bottomSizePlaceholder')}
            />
          </View>
          <View className="flex-1">
            <TextField
              testID="sizes.shoe"
              label={t('sizePrompt.shoe')}
              value={shoe}
              onChangeText={(v) => (setShoe(v), setError(null))}
              keyboardType="decimal-pad"
              maxLength={4}
              placeholder={t('body.shoeSizePlaceholder')}
            />
          </View>
        </View>
        {error ? (
          <Text variant="caption" tone="danger" accessibilityRole="alert" testID="sizes.error">
            {error}
          </Text>
        ) : null}
        <Text variant="caption" tone="muted">
          {t('sizes.note')}
        </Text>
      </ScrollView>
      <View className="px-6 pt-2" style={{ paddingBottom: Math.max(insets.bottom, 16) + 8 }}>
        <Button testID="sizes.save" label={t('beauty.saveEdit')} onPress={submit} />
      </View>
    </KeyboardAvoider>
  );
}

/** 28d Profil › Bedenlerim (request 2026-12-23 §3.1): the top, bottom and shoe sizes; height and weight stay on 04. */
export default function MySizesScreen() {
  const { t } = useTranslation();
  const query = useBodyProfile();
  return (
    <Screen>
      <ScreenHeader leading="back" title={t('me.menu.sizes')} />
      <ScreenState query={query}>{(profile) => <SizesForm key={profile?.baseVersion ?? 'new'} profile={profile} />}</ScreenState>
    </Screen>
  );
}
