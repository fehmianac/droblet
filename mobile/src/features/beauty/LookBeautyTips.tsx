import { router } from 'expo-router';
import { ChevronRight } from 'lucide-react-native';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import { Pressable, View } from 'react-native';

import type { BeautyTip } from '@/api/contracts/beauty';
import { Icon } from '@/components/ui/Icon';
import { ImageSlot } from '@/components/ui/ImageSlot';
import { Text } from '@/components/ui/Text';
import { useAppLanguage } from '@/i18n/useAppLanguage';
import { formatMoney } from '@/lib/format';
import { toDisplayUpper } from '@/lib/upper';
import { useTeenRules } from '@/features/teen/store';

import { useLookBeautyTips } from './api';
import { BeautyImage, ShadeDot } from './parts';

/** The reason line, built in the app from the server's code (and the colour's name it sent). */
export function tipReasonText(tip: BeautyTip, t: TFunction): string {
  const color = tip.lookColorName?.toLocaleLowerCase();
  if ((tip.reason === 'toneOnTone' || tip.reason === 'contrast') && !color) return t('beauty.tipReason.season');
  return t(`beauty.tipReason.${tip.reason}`, { color });
}

function TipRow({ tip, first }: { tip: BeautyTip; first: boolean }) {
  const { t } = useTranslation();
  const language = useAppLanguage();
  const name = tip.item ? [tip.item.brand, tip.item.name].filter(Boolean).join(' ') : [tip.product?.brandName, tip.product?.name].filter(Boolean).join(' ');
  const shade = tip.item?.shadeName ?? null;
  const reason = tipReasonText(tip, t);
  const eyebrow = toDisplayUpper(`${t(`beauty.tipKind.${tip.kind}`)} · ${t(`beauty.tipSource.${tip.source}`)}`, language);
  const open = () =>
    tip.item
      ? router.push({ pathname: '/beauty/[id]', params: { id: tip.item.id } })
      : tip.product
        ? router.push({ pathname: '/shop/product/[id]', params: { id: tip.product.id } })
        : undefined;
  return (
    <Pressable
      testID={`beauty-tip-${tip.kind}`}
      onPress={open}
      accessibilityRole="button"
      accessibilityLabel={t('beauty.tipA11y', { kind: t(`beauty.tipKind.${tip.kind}`), name, reason })}
      className={`min-h-[64px] flex-row items-center gap-3 py-2.5 active:opacity-70 ${first ? '' : 'border-t border-line'}`}
    >
      {tip.item ? (
        <BeautyImage item={tip.item} className="h-12 w-10 rounded-[8px]" glyph={18} />
      ) : (
        <ImageSlot uri={tip.product?.imageUrl ?? null} className="h-12 w-10 rounded-[8px]" placeholder={{ kind: 'garment', category: 'accessory' }} />
      )}
      <View className="flex-1 gap-0.5">
        <Text variant="caption" tone="muted">
          {eyebrow}
        </Text>
        <View className="flex-row items-center gap-1.5">
          {tip.item?.shadeHex ? <ShadeDot hex={tip.item.shadeHex} size={12} /> : null}
          <Text variant="bodyMedium" numberOfLines={1} className="flex-1">
            {shade ? `${name} · ${shade}` : name}
          </Text>
        </View>
        <Text variant="caption" tone="muted" numberOfLines={2}>
          {reason}
        </Text>
      </View>
      {tip.product ? (
        <View className="items-end gap-1">
          {tip.product.price ? <Text variant="caption">{formatMoney(tip.product.price)}</Text> : null}
          <View className="rounded-pill bg-ink px-3 py-1.5">
            <Text variant="label" tone="paper">
              {t('beauty.tipBuy')}
            </Text>
          </View>
        </View>
      ) : (
        <Icon icon={ChevronRight} size={18} tone="muted" />
      )}
    </Pressable>
  );
}

/**
 * 14g "BU KOMBİNLE ŞUNU DENE" (Güzellik 2. faz) under the look's pieces: a lipstick, a nail polish and a perfume that
 * suit it — chosen on the server by rules (colour harmony, occasion, season; no AI call), the bag first, the store
 * after. Hidden while loading, on error and when nothing fits; a teen never gets store lines (the server leaves them
 * out, the app hides any that slip through).
 */
export function LookBeautyTips({ lookId, enabled = true }: { lookId: string; enabled?: boolean }) {
  const { t } = useTranslation();
  const hideCommerce = useTeenRules().hide.commerce;
  const query = useLookBeautyTips(lookId, { enabled });
  const tips = (query.data?.tips ?? []).filter((tip) => !(hideCommerce && tip.source === 'catalog'));
  if (tips.length === 0) return null;
  return (
    <View className="gap-2 pt-2" testID="look-beauty-tips">
      <Text variant="eyebrow" accessibilityRole="header">
        {t('beauty.tipsEyebrow')}
      </Text>
      <View className="rounded-card border border-line bg-paper px-4">
        {tips.map((tip, index) => (
          <TipRow key={tip.kind} tip={tip} first={index === 0} />
        ))}
      </View>
      <Text variant="caption" tone="muted">
        {t('beauty.tipsNote')}
      </Text>
    </View>
  );
}
