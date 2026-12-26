import { router } from 'expo-router';
import { ChevronRight } from 'lucide-react-native';
import { useTranslation } from 'react-i18next';
import { Pressable, ScrollView, View } from 'react-native';

import { TabBarSpacer } from '@/components/navigation/tabBarOverlap';
import { Icon } from '@/components/ui/Icon';
import { Screen } from '@/components/ui/Screen';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { useKidFriends } from '@/features/kids/api';
import { ChildHeader, KidAvatar } from '@/features/kids/parts';
import { useChildMode } from '@/features/kids/useChildMode';
import { formatDate } from '@/lib/format';

/** Canvas CocukArkadaslar A: only friends both parents approved. No messages, no comments — hearts only. */
export default function ChildFriendsScreen() {
  const { t } = useTranslation();
  const mode = useChildMode();
  const query = useKidFriends(mode?.childId ?? '');
  if (!mode) return null;
  return (
    <Screen bottom={false}>
      <ScreenState query={query}>
        {(friends) => (
          <ScrollView contentContainerClassName="gap-3 pb-10">
            <ChildHeader mode={mode} subtitle={t('kids.friends.intro')} />
            {friends.length === 0 ? (
              <Text variant="body" tone="muted" className="px-gutter py-6 text-center">
                {t('kids.friends.empty')}
              </Text>
            ) : (
              <View className="mx-gutter rounded-card border border-line bg-paper">
                {friends.map((f, i) => (
                  <Pressable
                    key={f.friendshipId}
                    testID={`kids-friend-${f.friendshipId}`}
                    onPress={() => router.push({ pathname: '/child/friend/[friendshipId]', params: { friendshipId: f.friendshipId } })}
                    accessibilityRole="button"
                    className={`flex-row items-center gap-3 px-3.5 py-2.5 active:opacity-70 ${i === 0 ? '' : 'border-t border-line'}`}
                  >
                    <KidAvatar kind={f.avatar} size={40} />
                    <View className="flex-1">
                      <Text variant="bodyMedium">{f.name}</Text>
                      <Text variant="caption" tone="muted">
                        {t('kids.friends.since', { date: formatDate(new Date(f.since), { day: 'numeric', month: 'short' }) })}
                      </Text>
                    </View>
                    <Icon icon={ChevronRight} size={16} />
                  </Pressable>
                ))}
              </View>
            )}
            <Text variant="caption" tone="muted" className="px-gutter">
              {t('kids.friends.note')}
            </Text>
            <TabBarSpacer bar="child" />
          </ScrollView>
        )}
      </ScreenState>
    </Screen>
  );
}
