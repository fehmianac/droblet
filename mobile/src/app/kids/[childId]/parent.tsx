import { router, useLocalSearchParams } from 'expo-router';
import { Check } from 'lucide-react-native';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';

import type { ChildProfile, ParentWish } from '@/api/contracts/kids';
import { ToggleRow } from '@/components/blocks/rows';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Chip } from '@/components/ui/Chip';
import { Icon } from '@/components/ui/Icon';
import { Screen } from '@/components/ui/Screen';
import { ScreenHeader } from '@/components/ui/ScreenHeader';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { TextField } from '@/components/ui/TextField';
import { toast } from '@/components/ui/toast';
import {
  changePin,
  useDeleteChild,
  useKidFriends,
  useKidsState,
  useParentWishes,
  useRemoveFriend,
  useSetWishStatus,
  useUpdateChild,
} from '@/features/kids/api';
import { KidAvatar } from '@/features/kids/parts';
import { formatMoney } from '@/lib/format';

function Section({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <View className="gap-2">
      <Text variant="eyebrow">{title}</Text>
      <View className="rounded-card border border-line bg-paper">{children}</View>
    </View>
  );
}

function WishRow({ wish, first }: { wish: ParentWish; first: boolean }) {
  const { t } = useTranslation();
  const status = useSetWishStatus();
  const p = wish.product;
  const bought = wish.status === 'bought';
  return (
    <View className={`gap-2 px-4 py-3 ${first ? '' : 'border-t border-line'}`} testID={`kids-parent-wish-${wish.productId}`}>
      <View className="flex-row items-start gap-3">
        <View className="flex-1 gap-0.5">
          <Text variant="bodyMedium">{p?.name ?? wish.productId}</Text>
          <Text variant="caption" tone="muted">
            {[p?.brandName, p?.series].filter(Boolean).join(' · ')}
          </Text>
        </View>
        {p ? <Text variant="price">{formatMoney({ amountMinor: p.priceMinor, currency: p.currency ?? 'TRY' })}</Text> : null}
      </View>
      <View className="flex-row items-center gap-2">
        {bought ? (
          <Chip label={t('kids.parent.bought')} trailingIcon={Check} selected onPress={() => status.mutate({ childId: wish.childId, productId: wish.productId, status: 'open' })} />
        ) : (
          <>
            {p ? (
              <Button size="md" label={t('kids.parent.buy')} onPress={() => router.push({ pathname: '/shop/product/[id]', params: { id: p.id } })} testID={`kids-parent-buy-${wish.productId}`} />
            ) : null}
            <Chip
              label={t('kids.parent.markBought')}
              testID={`kids-parent-bought-${wish.productId}`}
              onPress={() => status.mutate({ childId: wish.childId, productId: wish.productId, status: 'bought' }, { onError: () => toast.error(t('kids.parent.failed')) })}
            />
          </>
        )}
      </View>
    </View>
  );
}

function PinChangeSheet({ visible, onClose }: { visible: boolean; onClose: () => void }) {
  const { t } = useTranslation();
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const save = async () => {
    if (!/^\d{4}$/.test(current) || !/^\d{4}$/.test(next)) return setError(t('kids.new.pinInvalid'));
    setBusy(true);
    try {
      const answer = await changePin(current, next);
      if (answer.ok) {
        toast.success(t('kids.parent.pinChanged'));
        setCurrent('');
        setNext('');
        onClose();
      } else setError(answer.locked ? t('kids.pin.locked') : t('kids.pin.wrong', { count: answer.attemptsLeft }));
    } catch {
      setError(t('kids.parent.failed'));
    } finally {
      setBusy(false);
    }
  };
  const digits = (v: string) => v.replace(/\D/g, '').slice(0, 4);
  return (
    <BottomSheet visible={visible} onClose={onClose} title={t('kids.parent.changePin')}>
      <View className="gap-3">
        <TextField label={t('kids.parent.currentPin')} value={current} onChangeText={(v) => setCurrent(digits(v))} keyboardType="number-pad" secureTextEntry maxLength={4} />
        <TextField label={t('kids.parent.newPin')} value={next} onChangeText={(v) => setNext(digits(v))} keyboardType="number-pad" secureTextEntry maxLength={4} />
        {error ? (
          <Text variant="caption" tone="danger" accessibilityRole="alert">
            {error}
          </Text>
        ) : null}
        <Button label={t('kids.parent.pinSave')} onPress={() => void save()} loading={busy} />
      </View>
    </BottomSheet>
  );
}

function Controls({ profile }: { profile: ChildProfile }) {
  const { t } = useTranslation();
  const friends = useKidFriends(profile.id);
  const wishes = useParentWishes();
  const update = useUpdateChild();
  const removeFriend = useRemoveFriend(profile.id);
  const remove = useDeleteChild();
  const [pinSheet, setPinSheet] = useState(false);
  const [confirm, setConfirm] = useState(false);
  const mine = (wishes.data ?? []).filter((w) => w.childId === profile.id);

  return (
    <ScrollView contentContainerClassName="gap-5 px-gutter pb-10">
      <View className="flex-row items-center gap-3">
        <KidAvatar kind={profile.avatar} size={52} />
        <View className="flex-1">
          <Text variant="h3">{profile.name}</Text>
          <Text variant="caption" tone="muted">
            {t('kids.parent.line', { age: t('kids.age', { count: profile.age }), items: profile.counts.items, collection: profile.counts.collection })}
          </Text>
        </View>
      </View>

      <View className="gap-2">
        <Text variant="eyebrow">{t('kids.parent.sharingSection')}</Text>
        <View className="rounded-card border border-line bg-paper" testID="kids-parent-sharing">
          <ToggleRow
            first
            label={t('kids.parent.sharing')}
            value={profile.sharingEnabled}
            onChange={(value) => update.mutate({ childId: profile.id, sharingEnabled: value }, { onError: () => toast.error(t('kids.parent.failed')) })}
          />
        </View>
        <Text variant="caption" tone="muted">
          {t('kids.parent.sharingNote')}
        </Text>
      </View>

      <Section title={t('kids.parent.friendsSection')}>
        {(friends.data ?? []).length === 0 ? (
          <Text variant="body" tone="muted" className="px-4 py-3">
            {t('kids.parent.noFriends')}
          </Text>
        ) : (
          (friends.data ?? []).map((f, i) => (
            <View key={f.friendshipId} className={`flex-row items-center gap-3 px-4 py-2.5 ${i === 0 ? '' : 'border-t border-line'}`}>
              <KidAvatar kind={f.avatar} size={36} />
              <Text variant="bodyMedium" className="flex-1">
                {f.name}
              </Text>
              <Chip
                label={t('kids.parent.removeFriend')}
                testID={`kids-parent-unfriend-${f.friendshipId}`}
                onPress={() =>
                  removeFriend.mutate(f.friendshipId, { onSuccess: () => toast.success(t('kids.parent.friendRemoved')), onError: () => toast.error(t('kids.parent.failed')) })
                }
              />
            </View>
          ))
        )}
        <View className="border-t border-line px-2 py-1">
          <Button
            variant="text"
            label={t('kids.parent.addFriend')}
            onPress={() => router.push({ pathname: '/kids/[childId]/friend-add', params: { childId: profile.id } })}
            testID="kids-parent-add-friend"
          />
        </View>
      </Section>

      <View className="gap-2">
        <Section title={t('kids.parent.wishSection')}>
          {mine.length === 0 ? (
            <Text variant="body" tone="muted" className="px-4 py-3">
              {t('kids.parent.noWishes')}
            </Text>
          ) : (
            mine.map((w, i) => <WishRow key={w.productId} wish={w} first={i === 0} />)
          )}
        </Section>
        <Text variant="caption" tone="muted">
          {t('kids.parent.priceNote')}
        </Text>
      </View>

      <Section title={t('kids.parent.rulesSection')}>
        {(['purchase', 'price', 'tryOn', 'cosmetics'] as const).map((rule, i) => (
          <View key={rule} className={`flex-row items-start gap-3 px-4 py-2.5 ${i === 0 ? '' : 'border-t border-line'}`}>
            <Icon icon={Check} size={16} />
            <Text variant="body" className="flex-1">
              {t(`kids.parent.rule.${rule}`)}
            </Text>
          </View>
        ))}
      </Section>

      <View className="gap-2">
        <Button variant="secondary" label={t('kids.parent.changePin')} onPress={() => setPinSheet(true)} testID="kids-parent-pin" />
        <Button variant="text" label={t('kids.parent.deleteProfile')} onPress={() => setConfirm(true)} testID="kids-parent-delete" />
        <Text variant="caption" tone="muted" className="text-center">
          {t('kids.parent.deleteNote')}
        </Text>
      </View>

      <PinChangeSheet visible={pinSheet} onClose={() => setPinSheet(false)} />
      <BottomSheet visible={confirm} onClose={() => setConfirm(false)} title={t('kids.parent.deleteTitle', { name: profile.name })}>
        <View className="gap-2">
          <Text variant="body" tone="muted">
            {t('kids.parent.deleteNote')}
          </Text>
          <Button
            testID="kids-parent-delete-confirm"
            variant="danger"
            label={t('kids.parent.deleteProfile')}
            loading={remove.isPending}
            onPress={() =>
              remove.mutate(profile.id, {
                onSuccess: () => {
                  setConfirm(false);
                  toast.success(t('kids.parent.deleted'));
                  router.back();
                },
                onError: () => toast.error(t('kids.parent.failed')),
              })
            }
          />
          <Button variant="text" label={t('common.cancel')} onPress={() => setConfirm(false)} />
        </View>
      </BottomSheet>
    </ScrollView>
  );
}

/** Canvas CocukEbeveynKontrol: sharing, approved friends, the wish list with prices (parent only), the rules, PIN, deletion. */
export default function KidsParentScreen() {
  const { t } = useTranslation();
  const { childId = '' } = useLocalSearchParams<{ childId: string }>();
  const query = useKidsState();
  return (
    <Screen>
      <ScreenHeader leading="back" title={t('kids.parent.title')} />
      <ScreenState query={query} error={{ message: t('kids.loadFailed') }}>
        {(state) => {
          const profile = state.profiles.find((p) => p.id === childId);
          return profile ? (
            <Controls profile={profile} />
          ) : (
            <Text variant="body" tone="muted" className="px-gutter" testID="state-not-found">
              {t('kids.parent.gone')}
            </Text>
          );
        }}
      </ScreenState>
    </Screen>
  );
}
