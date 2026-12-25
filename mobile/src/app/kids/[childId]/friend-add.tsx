import { useLocalSearchParams } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ScrollView, Share, View } from 'react-native';

import { ApiError } from '@/api/errors';
import { Button } from '@/components/ui/Button';
import { KeyboardAvoider } from '@/components/ui/KeyboardAvoider';
import { Screen } from '@/components/ui/Screen';
import { ScreenHeader } from '@/components/ui/ScreenHeader';
import { Text } from '@/components/ui/Text';
import { TextField } from '@/components/ui/TextField';
import { toast } from '@/components/ui/toast';
import { useAcceptFriendCode, useFriendCode, useKidsState } from '@/features/kids/api';

const DAY_MS = 86_400_000;

/** Whole days left on the code (it is valid for Kids:FriendCodeDays from its creation). */
const daysLeft = (expiresAt: string, now: number) => Math.max(1, Math.round((new Date(expiresAt).getTime() - now) / DAY_MS));

/**
 * Canvas CocukArkadasEkle (parent only): a friendship needs both parents — this parent shares a one-time code, the other
 * parent enters it on their own child's profile. There is no search, no public profile and no way for a child to add one.
 */
export default function KidsFriendAddScreen() {
  const { t } = useTranslation();
  const { childId = '' } = useLocalSearchParams<{ childId: string }>();
  const state = useKidsState();
  const name = state.data?.profiles.find((p) => p.id === childId)?.name ?? '';
  const code = useFriendCode(childId);
  const accept = useAcceptFriendCode(childId);
  const [entered, setEntered] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [createdAt, setCreatedAt] = useState(0);

  const confirm = () =>
    accept.mutate(entered.trim(), {
      onSuccess: (friend) => {
        setEntered('');
        toast.success(t('kids.friendAdd.added', { name: friend.name }));
      },
      onError: (e) => {
        const c = e instanceof ApiError ? e.code : null;
        setError(
          t(
            c === 'friend_code_invalid'
              ? 'kids.friendAdd.invalid'
              : c === 'friend_code_own_child'
                ? 'kids.friendAdd.own'
                : c === 'already_friends'
                  ? 'kids.friendAdd.already'
                  : c === 'kid_friend_limit_reached'
                    ? 'kids.friendAdd.limit'
                    : 'kids.friendAdd.failed',
          ),
        );
      },
    });

  return (
    <Screen>
      <ScreenHeader leading="back" title={t('kids.friendAdd.title')} />
      <KeyboardAvoider>
        <ScrollView contentContainerClassName="gap-5 px-gutter pb-10" keyboardShouldPersistTaps="handled">
          <View className="gap-1.5">
            {name ? <Text variant="h3">{t('kids.friendAdd.forChild', { name })}</Text> : null}
            <Text variant="body" tone="muted">
              {t('kids.friendAdd.intro')}
            </Text>
          </View>
          <View className="gap-2">
            <Text variant="eyebrow">{t('kids.friendAdd.shareSection')}</Text>
            <View className="items-center gap-2 rounded-card border border-line bg-paper p-4">
              {code.data ? (
                <>
                  <Text variant="display" testID="kids-friend-code" selectable>
                    {code.data.code}
                  </Text>
                  <Text variant="caption" tone="muted">
                    {t('kids.friendAdd.valid', { count: daysLeft(code.data.expiresAt, createdAt) })}
                  </Text>
                  <Button
                    size="md"
                    label={t('kids.friendAdd.shareCode')}
                    onPress={() => void Share.share({ message: t('kids.friendAdd.shareMessage', { code: code.data.code }) }).catch(() => undefined)}
                  />
                </>
              ) : (
                <Button
                  size="md"
                  label={t('kids.friendAdd.createCode')}
                  loading={code.isPending}
                  onPress={() =>
                    code.mutate(undefined, { onSuccess: () => setCreatedAt(Date.now()), onError: () => toast.error(t('kids.friendAdd.failed')) })
                  }
                  testID="kids-friend-create-code"
                />
              )}
            </View>
          </View>
          <View className="gap-2">
            <Text variant="eyebrow">{t('kids.friendAdd.enterSection')}</Text>
            <TextField
              testID="kids-friend-enter"
              label={t('kids.friendAdd.codePlaceholder')}
              value={entered}
              autoCapitalize="characters"
              autoCorrect={false}
              maxLength={12}
              error={error}
              onChangeText={(v) => {
                setEntered(v.toUpperCase());
                setError(null);
              }}
            />
            <Button label={t('kids.friendAdd.confirm')} onPress={confirm} loading={accept.isPending} disabled={entered.trim().length < 8} testID="kids-friend-confirm" />
          </View>
          <Text variant="caption" tone="muted">
            {t('kids.friendAdd.noPublic')}
          </Text>
        </ScrollView>
      </KeyboardAvoider>
    </Screen>
  );
}
