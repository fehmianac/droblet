import { router } from 'expo-router';
import { Check } from 'lucide-react-native';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Pressable, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { KID_AVATARS, KID_LIMITS, type KidAvatar as KidAvatarKind } from '@/api/contracts/kids';
import { ApiError } from '@/api/errors';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Chip, ChipRow } from '@/components/ui/Chip';
import { Icon } from '@/components/ui/Icon';
import { KeyboardAvoider } from '@/components/ui/KeyboardAvoider';
import { Screen } from '@/components/ui/Screen';
import { ScreenHeader } from '@/components/ui/ScreenHeader';
import { Text } from '@/components/ui/Text';
import { TextField } from '@/components/ui/TextField';
import { toast } from '@/components/ui/toast';
import { useCreateChild, useKidsState } from '@/features/kids/api';
import { KidAvatar } from '@/features/kids/parts';

const isPin = (v: string) => /^\d{4}$/.test(v);

/**
 * Canvas CocukProfilAc (request 2026-12-23 §10): the parent opens the profile — a name or nickname, the birth year
 * (placeholder age range from the server), an illustrated avatar (never a photo), the parent PIN with the first profile,
 * and the parent declaration with the draft privacy notice. Both texts are marked [HUKUK ONAYI] until a lawyer sets them.
 */
export default function NewChildScreen() {
  const { t } = useTranslation();
  const insets = useSafeAreaInsets();
  const state = useKidsState();
  const create = useCreateChild();
  const minAge = state.data?.minAge ?? 3;
  const maxAge = state.data?.maxAge ?? 12;
  const thisYear = new Date().getFullYear();
  const years = Array.from({ length: maxAge - minAge + 1 }, (_, i) => thisYear - minAge - i);
  const [name, setName] = useState('');
  const [year, setYear] = useState<number | null>(null);
  const [avatar, setAvatar] = useState<KidAvatarKind>('bear');
  const [pin, setPin] = useState('');
  const [confirmed, setConfirmed] = useState(false);
  const [notice, setNotice] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const needsPin = state.data ? !state.data.hasPin : true;

  const submit = () => {
    if (!name.trim()) return setError(t('kids.new.nameRequired'));
    if (year === null) return setError(t('kids.new.ageRange', { min: minAge, max: maxAge }));
    if (needsPin && !isPin(pin)) return setError(t('kids.new.pinInvalid'));
    if (!confirmed) return setError(t('kids.new.declarationRequired'));
    create.mutate(
      {
        name: name.trim(),
        birthYear: year,
        avatar,
        pin: needsPin ? pin : null,
        confirmParent: true,
        consentTextVersion: state.data?.consentTextVersion ?? '',
      },
      {
        onSuccess: (profile) => {
          toast.success(t('kids.new.created', { name: profile.name }));
          router.back();
        },
        onError: (e) => {
          const code = e instanceof ApiError ? e.code : null;
          if (code === 'child_age_out_of_range') return setError(t('kids.new.ageRange', { min: minAge, max: maxAge }));
          if (code === 'child_profile_limit_reached') return setError(t('kids.new.limit', { count: state.data?.maxProfiles ?? 5 }));
          if (code === 'pin_required') return setError(t('kids.new.pinInvalid'));
          if (code === 'consent_version_outdated') void state.refetch();
          toast.error(t('kids.new.failed'));
        },
      },
    );
  };

  return (
    <Screen>
      <ScreenHeader leading="close" title={t('kids.new.title')} />
      <KeyboardAvoider>
        <ScrollView contentContainerClassName="gap-5 px-gutter pb-6" keyboardShouldPersistTaps="handled">
          <TextField
            testID="kids-new-name"
            label={t('kids.new.name')}
            value={name}
            onChangeText={(v) => {
              setName(v);
              setError(null);
            }}
            maxLength={KID_LIMITS.childName}
          />
          <View className="gap-1.5">
            <Text variant="label">
              {t('kids.new.birthYear')} {year !== null ? t('kids.new.ageSuffix', { count: thisYear - year }) : ''}
            </Text>
            <View className="-mx-gutter">
              <ChipRow>
                {years.map((y) => (
                  <Chip key={y} testID={`kids-new-year-${y}`} label={String(y)} selected={year === y} onPress={() => setYear(y)} />
                ))}
              </ChipRow>
            </View>
          </View>
          <View className="gap-2">
            <Text variant="label">{t('kids.new.avatar')}</Text>
            <View className="flex-row flex-wrap gap-3">
              {KID_AVATARS.map((kind) => (
                <Pressable
                  key={kind}
                  testID={`kids-new-avatar-${kind}`}
                  onPress={() => setAvatar(kind)}
                  accessibilityRole="radio"
                  accessibilityState={{ selected: avatar === kind }}
                  accessibilityLabel={t(`kids.avatarName.${kind}`)}
                >
                  <KidAvatar kind={kind} size={52} ring={avatar === kind} />
                </Pressable>
              ))}
            </View>
            <Text variant="caption" tone="muted">
              {t('kids.new.avatarHint')}
            </Text>
          </View>
          {needsPin ? (
            <TextField
              testID="kids-new-pin"
              label={t('kids.new.pin')}
              hint={t('kids.new.pinHint')}
              value={pin}
              onChangeText={(v) => {
                setPin(v.replace(/\D/g, '').slice(0, 4));
                setError(null);
              }}
              keyboardType="number-pad"
              secureTextEntry
              maxLength={4}
            />
          ) : (
            <Text variant="caption" tone="muted">
              {t('kids.new.pinKnown')}
            </Text>
          )}
          <Pressable
            testID="kids-new-confirm"
            onPress={() => {
              setConfirmed(!confirmed);
              setError(null);
            }}
            accessibilityRole="checkbox"
            accessibilityState={{ checked: confirmed }}
            className="flex-row items-start gap-3"
          >
            <View className={`mt-0.5 h-5 w-5 items-center justify-center rounded-[5px] border border-ink ${confirmed ? 'bg-ink' : ''}`}>
              {confirmed ? <Icon icon={Check} size={14} tone="cream" /> : null}
            </View>
            <Text variant="body" className="flex-1">
              {t('kids.new.declaration')}
            </Text>
          </Pressable>
          <Button variant="text" className="-ml-2 self-start" label={t('kids.new.consentLink')} onPress={() => setNotice(true)} testID="kids-new-notice" />
          <Text variant="caption" tone="muted">
            {t('kids.new.noPhotoNote')}
          </Text>
          {error ? (
            <Text variant="caption" tone="danger" accessibilityRole="alert" testID="kids-new-error">
              {error}
            </Text>
          ) : null}
        </ScrollView>
        <View className="px-gutter pt-2" style={{ paddingBottom: Math.max(insets.bottom, 16) + 8 }}>
          <Button testID="kids-new-submit" label={t('kids.new.submit')} onPress={submit} loading={create.isPending} />
        </View>
      </KeyboardAvoider>
      <BottomSheet visible={notice} onClose={() => setNotice(false)} title={t('kids.new.consentTitle')}>
        <ScrollView className="max-h-[420px]">
          <Text variant="body">{t('kids.new.consentBody')}</Text>
        </ScrollView>
      </BottomSheet>
    </Screen>
  );
}
