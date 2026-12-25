import { router } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';

import type { ChildProfile } from '@/api/contracts/kids';
import { useSession } from '@/auth/session';
import { Button } from '@/components/ui/Button';
import { Screen } from '@/components/ui/Screen';
import { ScreenHeader } from '@/components/ui/ScreenHeader';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { useKidsState } from '@/features/kids/api';
import { childModeStore } from '@/features/kids/mode';
import { KidAvatar } from '@/features/kids/parts';

function ProfileCard({ profile }: { profile: ChildProfile }) {
  const { t } = useTranslation();
  const session = useSession();
  const userId = session.status === 'signedIn' ? session.user.id : null;
  const open = () => {
    if (!userId) return;
    // The root layout's guard flips with the store: /kids closes and the child's closet (/child) opens.
    void childModeStore.enter({ userId, childId: profile.id, name: profile.name, avatar: profile.avatar });
  };
  return (
    <View className="gap-3 rounded-card border border-line bg-paper p-3.5" testID={`kids-profile-${profile.id}`}>
      <View className="flex-row items-center gap-3">
        <KidAvatar kind={profile.avatar} size={52} label={t(`kids.avatarName.${profile.avatar}`)} />
        <View className="flex-1 gap-0.5">
          <Text variant="h3">{profile.name}</Text>
          <Text variant="caption" tone="muted">
            {t('kids.age', { count: profile.age })}
          </Text>
          <Text variant="caption" tone="muted">
            {t('kids.counts', { items: profile.counts.items, collection: profile.counts.collection })}
          </Text>
        </View>
      </View>
      <View className="flex-row gap-2">
        <Button className="flex-1" size="md" label={t('kids.open')} onPress={open} testID={`kids-open-${profile.id}`} />
        <Button
          className="flex-1"
          size="md"
          variant="secondary"
          label={t('kids.parentControls')}
          onPress={() => router.push({ pathname: '/kids/[childId]/parent', params: { childId: profile.id } })}
          testID={`kids-controls-${profile.id}`}
        />
      </View>
    </View>
  );
}

/** Canvas CocukProfiller (request 2026-12-23 §1, §10): Profil › Çocuk dolabı — the parent's child profiles. */
export default function KidsProfilesScreen() {
  const { t } = useTranslation();
  const query = useKidsState();
  return (
    <Screen>
      <ScreenHeader leading="back" />
      <ScreenState query={query} error={{ message: t('kids.loadFailed') }}>
        {(state) => (
          <ScrollView contentContainerClassName="gap-4 px-gutter pb-10">
            <View className="gap-1.5">
              <Text variant="eyebrow">{t('kids.eyebrow')}</Text>
              <Text variant="display" accessibilityRole="header">
                {t('kids.title')}
              </Text>
              <Text variant="body" tone="muted">
                {state.profiles.length === 0 ? t('kids.empty') : t('kids.intro')}
              </Text>
              {state.profiles.length === 0 ? (
                <Text variant="body" tone="muted">
                  {t('kids.intro')}
                </Text>
              ) : null}
            </View>
            {!state.enabled ? (
              <Text variant="body" tone="muted">
                {t('kids.notAvailable')}
              </Text>
            ) : null}
            {state.profiles.map((p) => (
              <ProfileCard key={p.id} profile={p} />
            ))}
            {state.profiles.length > 0 ? (
              <Text variant="caption" tone="muted">
                {t('kids.openNote')}
              </Text>
            ) : null}
            {state.enabled && state.profiles.length < state.maxProfiles ? (
              <Button variant={state.profiles.length ? 'secondary' : 'primary'} label={t('kids.newProfile')} onPress={() => router.push('/kids/new')} testID="kids-new" />
            ) : null}
          </ScrollView>
        )}
      </ScreenState>
    </Screen>
  );
}
