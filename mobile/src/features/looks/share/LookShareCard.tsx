import type { Ref } from 'react';
import { useTranslation } from 'react-i18next';
import { View, type ViewInstance } from 'react-native';

import type { Look } from '@/api/contracts/looks';
import { lookCoverSource } from '@/api/imageSources';
import { LogoMark } from '@/components/brand/Logo';
import { Text } from '@/components/ui/Text';
import { LookCover, type ItemsById } from '@/features/looks/LookCover';
import { useAppLanguage } from '@/i18n/useAppLanguage';
import { toDisplayUpper } from '@/lib/upper';

export type ShareFormat = 'story' | 'post';

/** The card's own size in points: captured at 3× it is 1080×1920 (Story, 9:16) or 1080×1350 (Post, 4:5). */
export const CARD_SIZE: Record<ShareFormat, { width: number; height: number }> = {
  story: { width: 360, height: 640 },
  post: { width: 360, height: 450 },
};

/** A look with a catalogue piece carries "Ürünleri gör": the link goes in the message (§10), never on the picture. */
export function hasStorePieces(look: Look): boolean {
  return look.slots.some((s) => s.source === 'store');
}

type Props = { look: Look; format: ShareFormat; itemsById: ItemsById; ref?: Ref<ViewInstance> };

/**
 * 14d the shared picture (request 2026-12-23 §7): the "on you" image when there is one, else the look's cover; the
 * name, "occasion · N parça", the small Droblet mark and, with catalogue pieces, "Ürünleri gör · link açıklamada".
 * Drawn on the device and captured as a PNG — no AI.
 */
export function LookShareCard({ look, format, itemsById, ref }: Props) {
  const { t } = useTranslation();
  const language = useAppLanguage();
  const size = CARD_SIZE[format];
  const meta = t('calendarScreen.lookMeta', { occasion: t(`occasion.${look.occasion}`), pieces: t('product.piecesCount', { count: look.slots.length }) });
  return (
    <View ref={ref} collapsable={false} style={size} className="bg-sand p-[18px]" testID={`look-share-card-${format}`}>
      <View className="flex-1 overflow-hidden rounded-[14px]">
        <LookCover
          seed={look.id}
          figureHeight={format === 'story' ? 190 : 130}
          cover={look.tryOnImageUrl ? null : lookCoverSource(look)}
          tryOnImageUrl={look.tryOnImageUrl}
          slots={look.slots}
          itemsById={itemsById}
          className="h-full w-full"
        />
      </View>
      <View className="gap-1.5 pt-3.5">
        <Text variant="h2" numberOfLines={2}>
          {look.name}
        </Text>
        <View className="flex-row items-center justify-between gap-3">
          <Text variant="eyebrow" numberOfLines={1} className="flex-1">
            {toDisplayUpper(meta, language)}
          </Text>
          <View className="flex-row items-center gap-1.5">
            <LogoMark width={16} />
            <Text variant="caption">{t('brand.name')}</Text>
          </View>
        </View>
        {hasStorePieces(look) ? (
          <Text variant="badge" tone="accent" testID="look-share-card-products">
            {toDisplayUpper(t('lookShare.productsLine'), language)}
          </Text>
        ) : null}
      </View>
    </View>
  );
}
