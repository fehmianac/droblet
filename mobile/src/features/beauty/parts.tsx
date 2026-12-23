import { Droplet, Leaf, Scissors, Sparkles, SprayCan } from 'lucide-react-native';
import { useTranslation } from 'react-i18next';
import { View } from 'react-native';

import type { BeautyItem, BeautyType } from '@/api/contracts/beauty';
import { Icon } from '@/components/ui/Icon';
import { PlaceholderImage } from '@/components/ui/PlaceholderImage';

const TYPE_ICON = { makeup: Sparkles, skincare: Droplet, fragrance: SprayCan, haircare: Scissors, bodycare: Leaf } as const;

/** The product photo, or the type's line icon on sand (canvas 10g tiles). */
export function BeautyImage({ item, className, glyph = 40 }: { item: Pick<BeautyItem, 'imageUrl' | 'type'>; className: string; glyph?: number }) {
  if (item.imageUrl) return <PlaceholderImage uri={item.imageUrl} className={className} />;
  return (
    <View className={`items-center justify-center bg-sand ${className}`}>
      <Icon icon={TYPE_ICON[item.type ?? 'makeup']} size={glyph} tone="muted" />
    </View>
  );
}

/** The shade dot: the colour read from the product (makeup only). */
export function ShadeDot({ hex, size = 16 }: { hex: string | null; size?: number }) {
  if (!hex) return null;
  return <View style={{ width: size, height: size, borderRadius: size / 2, backgroundColor: hex }} className="border-[1.5px] border-paper" />;
}

/** "Makyaj · Ruj" / "Parfüm". */
export function useBeautyTypeLine() {
  const { t } = useTranslation();
  return (item: Pick<BeautyItem, 'type' | 'subtype'>) =>
    [item.type ? t(`beauty.type.${item.type}`) : null, item.subtype ? t(`beauty.subtype.${item.subtype}`) : null].filter(Boolean).join(' · ');
}

export type BeautyFilter = 'all' | BeautyType;
