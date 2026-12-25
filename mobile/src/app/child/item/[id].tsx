import { router, useLocalSearchParams } from 'expo-router';
import { Heart, Lock } from 'lucide-react-native';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';

import { isShareable } from '@/api/contracts/kids';
import { ToggleRow } from '@/components/blocks/rows';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Chip } from '@/components/ui/Chip';
import { Icon } from '@/components/ui/Icon';
import { Screen } from '@/components/ui/Screen';
import { ScreenHeader } from '@/components/ui/ScreenHeader';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { toast } from '@/components/ui/toast';
import { useDeleteKidItem, useKidItem, useSaveKidItem } from '@/features/kids/api';
import { KidImage } from '@/features/kids/parts';
import { useChildMode } from '@/features/kids/useChildMode';
import { useAppLanguage } from '@/i18n/useAppLanguage';
import { toDisplayUpper } from '@/lib/upper';

/**
 * Canvas CocukParca: a figure (shareable with approved friends, hearts) or a piece of clothing (never shared). No price,
 * no "Üzerimde gör". "Düzenle" opens the form, "Dolabımdan çıkar" removes it with its photo.
 */
export default function ChildItemScreen() {
  const { t } = useTranslation();
  const language = useAppLanguage();
  const mode = useChildMode();
  const childId = mode?.childId ?? '';
  const { id = '' } = useLocalSearchParams<{ id: string }>();
  const query = useKidItem(childId, id);
  const save = useSaveKidItem(childId);
  const remove = useDeleteKidItem(childId);
  const [confirm, setConfirm] = useState(false);
  const back = () => (router.canGoBack() ? router.back() : router.replace('/child'));

  return (
    <Screen>
      <ScreenHeader leading="back" />
      <ScreenState query={query} notFound={{ message: t('kids.detail.gone'), actionLabel: t('kids.detail.goneAction'), onAction: back }}>
        {(item) =>
          item ? (
            <ScrollView contentContainerClassName="gap-4 pb-10">
              <View className="px-gutter">
                <KidImage item={item} className="h-[300px] w-full rounded-[20px]" glyph={110} />
              </View>
              <View className="gap-1.5 px-gutter">
                {item.brand ? <Text variant="eyebrow">{toDisplayUpper(item.brand, language)}</Text> : null}
                <Text variant="h2">{item.name ?? ''}</Text>
                {item.series ? (
                  <Text variant="caption" tone="muted">
                    {t('kids.detail.series', { series: item.series })}
                  </Text>
                ) : null}
                <View className="flex-row flex-wrap gap-2 pt-1">
                  {item.category ? <Chip label={t(`kids.categoryName.${item.category}`)} /> : null}
                  {item.subtype ? <Chip label={t(`kids.subtype.${item.subtype as 'top'}`)} /> : null}
                  {item.occasions.map((o) => (
                    <Chip key={o} label={t(`kids.occasion.${o}`)} />
                  ))}
                  {item.ageMin !== null ? <Chip label={t('kids.detail.ageMin', { count: item.ageMin })} /> : null}
                </View>
              </View>
              {isShareable(item.category) ? (
                <View className="mx-gutter rounded-card border border-line bg-paper">
                  <ToggleRow
                    first
                    label={t('kids.detail.share')}
                    value={item.shared}
                    onChange={(shared) =>
                      save.mutate(
                        {
                          id: item.id,
                          baseVersion: item.version,
                          fields: { category: item.category, subtype: item.subtype, occasions: item.occasions, name: item.name, brand: item.brand, series: item.series, ageMin: item.ageMin, shared },
                        },
                        { onError: () => toast.error(t('kids.form.saveFailed')) },
                      )
                    }
                  />
                  <Text variant="caption" tone="muted" className="px-4 pb-3">
                    {t('kids.detail.shareHint')}
                  </Text>
                  {item.hearts > 0 ? (
                    <View className="flex-row items-center gap-1.5 border-t border-line px-4 py-2.5" testID="kids-item-hearts">
                      <Icon icon={Heart} size={15} filled tone="accent" />
                      <Text variant="caption">{t('kids.detail.hearts', { count: item.hearts })}</Text>
                    </View>
                  ) : null}
                </View>
              ) : (
                <View className="mx-gutter flex-row items-center gap-2 rounded-card bg-paper px-4 py-3" testID="kids-item-private">
                  <Icon icon={Lock} size={15} />
                  <Text variant="caption">{t('kids.detail.private')}</Text>
                </View>
              )}
              <View className="gap-1 px-gutter">
                <Button variant="secondary" label={t('kids.detail.edit')} onPress={() => router.push({ pathname: '/child/form', params: { id: item.id } })} testID="kids-item-edit" />
                <Button variant="text" label={t('kids.detail.remove')} onPress={() => setConfirm(true)} testID="kids-item-remove" />
              </View>
              <BottomSheet visible={confirm} onClose={() => setConfirm(false)} title={t('kids.detail.removeTitle')}>
                <View className="gap-2">
                  <Button
                    testID="kids-item-remove-confirm"
                    variant="danger"
                    label={t('kids.detail.removeConfirm')}
                    loading={remove.isPending}
                    onPress={() =>
                      remove.mutate(item.id, {
                        onSuccess: () => {
                          setConfirm(false);
                          toast.success(t('kids.detail.removed'));
                          back();
                        },
                        onError: () => toast.error(t('kids.form.saveFailed')),
                      })
                    }
                  />
                  <Button variant="text" label={t('common.cancel')} onPress={() => setConfirm(false)} />
                </View>
              </BottomSheet>
            </ScrollView>
          ) : (
            <Text variant="body" tone="muted" className="px-gutter" testID="state-not-found">
              {t('kids.detail.gone')}
            </Text>
          )
        }
      </ScreenState>
    </Screen>
  );
}
