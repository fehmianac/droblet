import AsyncStorage from '@react-native-async-storage/async-storage';
import { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { View } from 'react-native';

import { SIZES, type BodyProfile, type Size } from '@/api/contracts';
import { useBodyProfile, useSaveBodyProfile } from '@/api/profile';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Chip, ChipWrap } from '@/components/ui/Chip';
import { Text } from '@/components/ui/Text';
import { TextField } from '@/components/ui/TextField';

import { isBottomSize, isShoeSize, normalizeSize } from './sizes';

/**
 * 12‴ Bedenini kaydet (canvas gardirop, n_bedenkaydet; request 2026-12-23 §3.1): once a piece is saved from Parça ekle
 * and the body profile lacks the bottom or the shoe size, a sheet asks for the three sizes — once per user on this
 * phone ("Şimdi değil" never asks again). Without a body profile (04 was
 * skipped: no height) nothing is asked — the profile cannot be saved from here.
 */
export const sizePromptKey = (userId: string) => `droblet.sizePrompt.${userId}`;

let requested = false;
const listeners = new Set<() => void>();
const emit = () => listeners.forEach((l) => l());

export const sizePrompt = {
  /** A piece was just saved: the host decides whether the sheet opens. */
  request(): void {
    requested = true;
    emit();
  },
  reset(): void {
    requested = false;
    emit();
  },
};

/** Whether the sheet has anything to ask: a profile with the bottom or the shoe size missing. */
export function needsSizes(profile: BodyProfile | null | undefined): profile is BodyProfile {
  return !!profile && (!profile.bottomSize || !profile.shoeSize);
}

export function SizePromptHost({ userId }: { userId: string }) {
  const { t } = useTranslation();
  const want = useSyncExternalStore(
    (l) => {
      listeners.add(l);
      return () => listeners.delete(l);
    },
    () => requested,
  );
  const profile = useBodyProfile();
  const save = useSaveBodyProfile();
  const [open, setOpen] = useState(false);
  const [top, setTop] = useState<Size | null>(null);
  const [bottom, setBottom] = useState('');
  const [shoe, setShoe] = useState('');
  const [error, setError] = useState<string | null>(null);

  const mounted = useRef(true);
  useEffect(
    () => () => {
      mounted.current = false;
    },
    [],
  );

  useEffect(() => {
    if (!want || profile.isLoading) return;
    // Consumed here; the async check below must outlive this effect (reset() re-runs it at once).
    sizePrompt.reset();
    const current = profile.data;
    if (!needsSizes(current)) return;
    void (async () => {
      let seen = false;
      try {
        seen = (await AsyncStorage.getItem(sizePromptKey(userId))) === 'seen';
        if (!seen) await AsyncStorage.setItem(sizePromptKey(userId), 'seen');
      } catch {
        // Without storage the sheet may ask once more; nothing is lost.
      }
      if (!mounted.current || seen) return;
      setTop(current.size);
      setBottom(current.bottomSize ?? '');
      setShoe(current.shoeSize ?? '');
      setError(null);
      setOpen(true);
    })();
  }, [want, profile.isLoading, profile.data, userId]);

  const submit = () => {
    const current = profile.data;
    if (!current || !top) return;
    if (bottom.trim() !== '' && !isBottomSize(bottom)) return setError(t('body.bottomSizeInvalid'));
    if (shoe.trim() !== '' && !isShoeSize(shoe)) return setError(t('body.shoeSizeInvalid'));
    save.save({
      ...current,
      size: top,
      bottomSize: bottom.trim() === '' ? null : normalizeSize(bottom),
      shoeSize: shoe.trim() === '' ? null : normalizeSize(shoe),
    });
    setOpen(false);
  };

  return (
    <BottomSheet visible={open} onClose={() => setOpen(false)}>
      <View className="gap-3.5" testID="size-prompt">
        <View className="gap-1.5">
          <Text variant="eyebrow" tone="muted">
            {t('sizePrompt.eyebrow')}
          </Text>
          <Text variant="h2">{t('sizePrompt.title')}</Text>
          <Text variant="caption" tone="muted">
            {t('sizePrompt.body')}
          </Text>
        </View>
        <View className="gap-1.5">
          <Text variant="label">{t('sizePrompt.top')}</Text>
          <ChipWrap>
            {SIZES.map((s) => (
              <Chip key={s} testID={`size-prompt.top.${s}`} label={s} selected={top === s} onPress={() => setTop(s)} />
            ))}
          </ChipWrap>
        </View>
        <View className="flex-row gap-2.5">
          <View className="flex-1">
            <TextField
              testID="size-prompt.bottom"
              label={t('sizePrompt.bottom')}
              value={bottom}
              onChangeText={(v) => {
                setBottom(v);
                setError(null);
              }}
              autoCapitalize="characters"
              maxLength={4}
              placeholder={t('body.bottomSizePlaceholder')}
            />
          </View>
          <View className="flex-1">
            <TextField
              testID="size-prompt.shoe"
              label={t('sizePrompt.shoe')}
              value={shoe}
              onChangeText={(v) => {
                setShoe(v);
                setError(null);
              }}
              keyboardType="decimal-pad"
              maxLength={4}
              placeholder={t('body.shoeSizePlaceholder')}
            />
          </View>
        </View>
        {error ? (
          <Text variant="caption" tone="danger" accessibilityRole="alert">
            {error}
          </Text>
        ) : null}
        <Button testID="size-prompt.save" label={t('sizePrompt.save')} onPress={submit} />
        <Button testID="size-prompt.later" variant="text" label={t('sizePrompt.later')} onPress={() => setOpen(false)} />
      </View>
    </BottomSheet>
  );
}
