import { router, useLocalSearchParams } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Pressable, ScrollView, View } from 'react-native';

import type { BeautyItem } from '@/api/contracts/beauty';

import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Chip } from '@/components/ui/Chip';
import { Screen } from '@/components/ui/Screen';
import { ScreenHeader } from '@/components/ui/ScreenHeader';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { toast } from '@/components/ui/toast';
import { useBeautyItem, useDeleteBeauty } from '@/features/beauty/api';
import { daysUntil, usedShare } from '@/features/beauty/lifetime';
import { BeautyImage, ShadeDot, useBeautyTypeLine } from '@/features/beauty/parts';
import { useTeenRules } from '@/features/teen/store';
import { todayIso } from '@/features/trips/DateRangePicker';
import { useAppLanguage } from '@/i18n/useAppLanguage';
import { formatDate, formatMoney, parseLocalDate } from '@/lib/format';
import { toDisplayUpper } from '@/lib/upper';

function Row({ label, value, accessory }: { label: string; value: string; accessory?: React.ReactNode }) {
  return (
    <View className="flex-1 flex-row items-center gap-3">
      {accessory}
      <View className="flex-1">
        <Text variant="caption" tone="muted">
          {label}
        </Text>
        <Text variant="bodyMedium">{value}</Text>
      </View>
    </View>
  );
}

const longDay = (day: string) => formatDate(parseLocalDate(day), { day: 'numeric', month: 'short', year: 'numeric' });

/**
 * 11g+ KULLANIM SÜRESİ: opened / use by, the bar of the life used, the days left and the reminder line; then
 * "Mağazada aynısı var" with "Yenile" when the store sells the same product (never for a teen).
 */
function LifetimeCard({ item }: { item: BeautyItem }) {
  const { t } = useTranslation();
  const hideCommerce = useTeenRules().hide.commerce;
  const refill = hideCommerce ? null : (item.refill ?? null);
  if (!item.openedOn || !item.expiresOn) return null;
  const today = todayIso();
  const left = daysUntil(item.expiresOn, today);
  const share = usedShare(item.openedOn, item.expiresOn, today);
  const status = left < 0 ? t('beauty.expired') : left === 0 ? t('beauty.expiresToday') : t('beauty.expiresIn', { count: left });
  const shortDay = (day: string) => formatDate(parseLocalDate(day), { day: 'numeric', month: 'short' });
  const remind = item.remindOn ? t(item.remindOn <= today ? 'beauty.remindDid' : 'beauty.remindWill', { date: shortDay(item.remindOn) }) : null;
  return (
    <View className="gap-2.5 px-gutter" testID="beauty-lifetime-card">
      <Text variant="eyebrow" accessibilityRole="header">
        {t('beauty.lifetimeEyebrow')}
      </Text>
      <View className="gap-3 rounded-card border border-line bg-paper px-4 py-3">
        <View className="flex-row gap-3">
          <Row label={t('beauty.opened')} value={longDay(item.openedOn)} />
          <Row label={t('beauty.expires')} value={longDay(item.expiresOn)} />
        </View>
        <View className="h-1.5 overflow-hidden rounded-pill bg-sand" accessibilityRole="progressbar" accessibilityValue={{ min: 0, max: 100, now: Math.round(share * 100) }}>
          <View className={`h-full rounded-pill ${left <= 14 ? 'bg-accent' : 'bg-ink'}`} style={{ width: `${Math.round(share * 100)}%` }} />
        </View>
        <Text variant="caption" tone="muted" testID="beauty-lifetime-status">
          {remind ? `${status} ${remind}` : status}
        </Text>
      </View>
      {refill ? (
        <Pressable
          testID="beauty-refill"
          onPress={() => router.push({ pathname: '/shop/product/[id]', params: { id: refill.id } })}
          accessibilityRole="button"
          accessibilityLabel={t('beauty.refillA11y', { name: refill.name })}
          className="flex-row items-center gap-3 rounded-card border border-line bg-paper px-4 py-3 active:opacity-80"
        >
          <View className="flex-1 gap-0.5">
            <Text variant="bodyMedium">{t('beauty.refillTitle')}</Text>
            <Text variant="caption" tone="muted" numberOfLines={1}>
              {[refill.brandName, refill.name, refill.price ? formatMoney(refill.price) : null].filter(Boolean).join(' · ')}
            </Text>
          </View>
          <View className="rounded-pill bg-ink px-3.5 py-2">
            <Text variant="label" tone="paper">
              {t('beauty.refill')}
            </Text>
          </View>
        </Pressable>
      ) : null}
    </View>
  );
}

/** 11g Güzellik ürünü (request 2026-12-23 §4): photo, brand, type, shade, amount; "Düzenle" and "Çantamdan çıkar". */
export default function BeautyDetailScreen() {
  const { t } = useTranslation();
  const language = useAppLanguage();
  const { id = '' } = useLocalSearchParams<{ id: string }>();
  const query = useBeautyItem(id);
  const remove = useDeleteBeauty();
  const typeLine = useBeautyTypeLine();
  const [confirm, setConfirm] = useState(false);

  return (
    <Screen>
      <ScreenHeader
        leading="back"
        right={
          query.data ? (
            <Chip label={t('beauty.edit')} onPress={() => router.push({ pathname: '/beauty/form', params: { id } })} testID="beauty-edit" />
          ) : undefined
        }
      />
      <ScreenState
        query={query}
        notFound={{ message: t('beauty.gone'), actionLabel: t('beauty.goneAction'), onAction: () => router.dismissTo('/wardrobe/beauty') }}
      >
        {(item) =>
          item ? (
            <ScrollView contentContainerClassName="gap-4 pb-10">
              <View className="px-gutter">
                <BeautyImage item={item} className="h-[300px] w-full rounded-[20px]" glyph={96} />
              </View>
              <View className="gap-1.5 px-gutter">
                {item.brand ? <Text variant="eyebrow">{toDisplayUpper(item.brand, language)}</Text> : null}
                <Text variant="h2">{item.name ?? item.brand ?? ''}</Text>
                <Text variant="caption" tone="muted">
                  {typeLine(item)}
                </Text>
              </View>
              <View className="mx-gutter gap-3 rounded-card border border-line bg-paper px-4 py-3">
                {item.shadeName || item.shadeHex ? (
                  <Row label={t('beauty.shade')} value={item.shadeName ?? t('beauty.shadeColourOnly')} accessory={<ShadeDot hex={item.shadeHex} size={28} />} />
                ) : null}
                <View className="flex-row gap-3">
                  {item.amount ? <Row label={t('beauty.amount')} value={item.amount} /> : null}
                  <Row label={t('beauty.addedOn')} value={formatDate(new Date(item.createdAt), { day: 'numeric', month: 'short', year: 'numeric' })} />
                </View>
              </View>
              <LifetimeCard item={item} />
              <Button variant="text" label={t('beauty.remove')} onPress={() => setConfirm(true)} testID="beauty-remove" />
              <BottomSheet visible={confirm} onClose={() => setConfirm(false)} title={t('beauty.removeTitle')}>
                <View className="gap-2">
                  <Button
                    testID="beauty-remove-confirm"
                    variant="danger"
                    label={t('beauty.removeConfirm')}
                    loading={remove.isPending}
                    onPress={() =>
                      remove.mutate(item.id, {
                        onSuccess: () => {
                          setConfirm(false);
                          toast.success(t('beauty.removed'));
                          router.dismissTo('/wardrobe/beauty');
                        },
                        onError: () => toast.error(t('beauty.saveFailed')),
                      })
                    }
                  />
                  <Button variant="text" label={t('common.cancel')} onPress={() => setConfirm(false)} />
                </View>
              </BottomSheet>
            </ScrollView>
          ) : (
            <Text variant="body" tone="muted" className="px-gutter" testID="state-not-found">
              {t('beauty.gone')}
            </Text>
          )
        }
      </ScreenState>
    </Screen>
  );
}
