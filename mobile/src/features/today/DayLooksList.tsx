import { Check, Plus } from 'lucide-react-native';
import { useTranslation } from 'react-i18next';
import { Pressable, View } from 'react-native';

import type { Look } from '@/api/contracts/looks';
import { lookCoverSource } from '@/api/imageSources';
import { Button } from '@/components/ui/Button';
import { Icon } from '@/components/ui/Icon';
import { Text } from '@/components/ui/Text';
import { LookCover, type ItemsById } from '@/features/looks/LookCover';

type Props = {
  looks: readonly Look[];
  /** The looks worn that day ("✓ Giyildi"). */
  wornIds: ReadonlySet<string>;
  /** Today or a past day: "Giydim" is offered; a future day only plans. */
  canWear: boolean;
  itemsById: ItemsById;
  onOpen: (look: Look) => void;
  onToggleWorn: (look: Look) => void;
  onRemove: (look: Look) => void;
  /** null when the day is full. */
  onAdd: (() => void) | null;
};

/**
 * 09c Gün · birden fazla look (request 2026-12-23 §8.2): one row per look — cover, name, "occasion · N parça",
 * "Giydim" (filled "✓ Giyildi" once worn; tapping again undoes) and "Kaldır" (off this day only; the look stays in
 * the Lookbook) — then "Look ekle".
 */
export function DayLooksList({ looks, wornIds, canWear, itemsById, onOpen, onToggleWorn, onRemove, onAdd }: Props) {
  const { t } = useTranslation();
  return (
    <View testID="calendar-day-looks">
      {looks.map((look) => {
        const worn = wornIds.has(look.id);
        return (
          <View key={look.id} className="flex-row items-center gap-3 border-t border-line py-2.5" testID={`calendar-day-look-${look.id}`}>
            <Pressable
              onPress={() => onOpen(look)}
              accessibilityRole="button"
              accessibilityLabel={look.name}
              className="flex-1 flex-row items-center gap-3 active:opacity-70"
            >
              <View className="h-[70px] w-14 overflow-hidden rounded-[10px]">
                <LookCover
                  seed={look.id}
                  figureHeight={30}
                  cover={look.tryOnImageUrl ? null : lookCoverSource(look)}
                  tryOnImageUrl={look.tryOnImageUrl}
                  slots={look.slots}
                  itemsById={itemsById}
                  className="h-full w-full"
                />
              </View>
              <View className="flex-1">
                <Text variant="bodyMedium" numberOfLines={1}>
                  {look.name}
                </Text>
                <Text variant="caption" tone="muted" numberOfLines={1}>
                  {t('calendarScreen.lookMeta', { occasion: t(`occasion.${look.occasion}`), pieces: t('product.piecesCount', { count: look.slots.length }) })}
                </Text>
              </View>
            </Pressable>
            {canWear ? (
              <Pressable
                onPress={() => onToggleWorn(look)}
                accessibilityRole="button"
                accessibilityState={{ selected: worn }}
                accessibilityLabel={worn ? t('calendarScreen.wornA11y', { name: look.name }) : t('calendarScreen.wearA11y', { name: look.name })}
                hitSlop={{ top: 4, bottom: 4 }}
                className={`h-chip flex-row items-center gap-1 rounded-pill border px-3.5 active:opacity-80 ${worn ? 'border-feed-owned bg-feed-owned' : 'border-line'}`}
                testID={`calendar-wear-${look.id}`}
              >
                {worn ? <Icon icon={Check} size={13} tone="paper" /> : null}
                <Text variant="chip" tone={worn ? 'paper' : 'ink'} numberOfLines={1}>
                  {worn ? t('calendarScreen.wornChip') : t('calendarScreen.wearChip')}
                </Text>
              </Pressable>
            ) : null}
            <Pressable
              onPress={() => onRemove(look)}
              accessibilityRole="button"
              accessibilityLabel={t('calendarScreen.removeA11y', { name: look.name })}
              hitSlop={6}
              className="h-chip justify-center px-1.5 active:opacity-60"
              testID={`calendar-remove-${look.id}`}
            >
              <Text variant="chip" tone="muted">
                {t('calendarScreen.removeShort')}
              </Text>
            </Pressable>
          </View>
        );
      })}
      {onAdd ? (
        <View className="pt-2">
          <Button variant="secondary" icon={Plus} label={t('calendarScreen.addLook')} onPress={onAdd} testID="calendar-add-look" />
        </View>
      ) : null}
    </View>
  );
}
