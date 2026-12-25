import { useLocalSearchParams } from 'expo-router';
import { Heart } from 'lucide-react-native';
import { useTranslation } from 'react-i18next';
import { Pressable, ScrollView, View } from 'react-native';

import { Icon } from '@/components/ui/Icon';
import { Screen } from '@/components/ui/Screen';
import { ScreenHeader } from '@/components/ui/ScreenHeader';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { toast } from '@/components/ui/toast';
import { useFriendShelf, useHeart } from '@/features/kids/api';
import { KidImage, useOwner } from '@/features/kids/parts';
import { useChildMode } from '@/features/kids/useChildMode';

/** Canvas CocukArkadaslar B: the friend's shared collection, bags and hair accessories — no price, hearts only. */
export default function ChildFriendShelfScreen() {
  const { t } = useTranslation();
  const owner = useOwner();
  const mode = useChildMode();
  const childId = mode?.childId ?? '';
  const { friendshipId = '' } = useLocalSearchParams<{ friendshipId: string }>();
  const query = useFriendShelf(childId, friendshipId);
  const heart = useHeart(childId, friendshipId);
  return (
    <Screen>
      <ScreenHeader leading="back" title={query.data ? t('kids.friends.shelfOf', { owner: owner(query.data.friend.name) }) : undefined} />
      <ScreenState query={query} notFound={{ message: t('kids.friends.gone'), actionLabel: t('kids.detail.goneAction'), onAction: () => undefined }}>
        {(shelf) =>
          !shelf.sharingEnabled || shelf.items.length === 0 ? (
            <Text variant="body" tone="muted" className="px-gutter py-6 text-center" testID="kids-shelf-closed">
              {shelf.sharingEnabled ? t('kids.friends.shelfEmpty') : t('kids.friends.notSharing', { name: shelf.friend.name })}
            </Text>
          ) : (
            <ScrollView contentContainerClassName="flex-row flex-wrap justify-between gap-y-4 px-gutter pb-10">
              {shelf.items.map((item) => (
                <View key={item.id} className="w-[48%] gap-1.5" testID={`kids-shared-${item.id}`}>
                  <KidImage item={item} className="h-[140px] w-full rounded-[14px]" />
                  <Text variant="bodyMedium" numberOfLines={1}>
                    {item.name}
                  </Text>
                  <Pressable
                    testID={`kids-heart-${item.id}`}
                    onPress={() => heart.mutate({ itemId: item.id, on: !item.heartedByMe }, { onError: () => toast.error(t('kids.parent.failed')) })}
                    accessibilityRole="button"
                    accessibilityState={{ selected: item.heartedByMe }}
                    className={`h-9 flex-row items-center justify-center gap-1.5 rounded-pill border px-3 active:opacity-70 ${item.heartedByMe ? 'border-ink bg-ink' : 'border-line bg-paper'}`}
                  >
                    <Icon icon={Heart} size={14} filled={item.heartedByMe} tone={item.heartedByMe ? 'cream' : 'ink'} />
                    <Text variant="segment" tone={item.heartedByMe ? 'cream' : 'ink'}>
                      {item.heartedByMe ? t('kids.friends.hearted') : t('kids.friends.heart')}
                    </Text>
                  </Pressable>
                </View>
              ))}
            </ScrollView>
          )
        }
      </ScreenState>
    </Screen>
  );
}
