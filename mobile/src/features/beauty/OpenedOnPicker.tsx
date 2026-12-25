import { ChevronLeft, ChevronRight } from 'lucide-react-native';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Pressable, View } from 'react-native';

import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { IconButton } from '@/components/ui/IconButton';
import { Text } from '@/components/ui/Text';
import { monthGrid } from '@/features/trips/logic';
import { formatDate, formatMonthYear, parseLocalDate, weekdayShort } from '@/lib/format';

type Props = { visible: boolean; value: string | null; today: string; onPick: (day: string) => void; onClose: () => void };

/** Monday-first week; the labels come from Intl for the active language (2024-01-01 was a Monday). */
const weekdayLabels = () => Array.from({ length: 7 }, (_, i) => weekdayShort(new Date(2024, 0, 1 + i)));

function Body({ value, today, onPick }: Omit<Props, 'visible' | 'onClose'>) {
  const { t } = useTranslation();
  const anchor = parseLocalDate(value ?? today);
  const [month, setMonth] = useState({ year: anchor.getFullYear(), month: anchor.getMonth() });
  const max = parseLocalDate(today);
  const canGoNext = month.year < max.getFullYear() || (month.year === max.getFullYear() && month.month < max.getMonth());
  const shift = (delta: number) => {
    const d = new Date(month.year, month.month + delta, 1);
    setMonth({ year: d.getFullYear(), month: d.getMonth() });
  };
  return (
    <View className="gap-3">
      <Text variant="h3">{t('beauty.openedOnTitle')}</Text>
      <View className="flex-row items-center justify-between">
        <IconButton icon={ChevronLeft} variant="plain" onPress={() => shift(-1)} accessibilityLabel={t('tripNew.prevMonth')} />
        <Text variant="bodyMedium" accessibilityLiveRegion="polite">
          {formatMonthYear(new Date(month.year, month.month, 1))}
        </Text>
        <IconButton icon={ChevronRight} variant="plain" onPress={() => shift(1)} disabled={!canGoNext} accessibilityLabel={t('tripNew.nextMonth')} />
      </View>
      <View className="flex-row" accessible={false} importantForAccessibility="no-hide-descendants">
        {weekdayLabels().map((label, i) => (
          <View key={i} className="flex-1 items-center">
            <Text variant="caption" tone="muted" numberOfLines={1} maxFontSizeMultiplier={1.2}>
              {label}
            </Text>
          </View>
        ))}
      </View>
      <View className="gap-1">
        {monthGrid(month.year, month.month).map((week, w) => (
          <View key={w} className="flex-row">
            {week.map((date, i) => {
              if (!date) return <View key={i} className="h-11 flex-1" />;
              const disabled = date > today;
              const selected = date === value;
              const label = formatDate(parseLocalDate(date), { weekday: 'long', day: 'numeric', month: 'long' });
              return (
                <Pressable
                  key={date}
                  testID={`opened-on-${date}`}
                  onPress={() => onPick(date)}
                  disabled={disabled}
                  accessibilityRole="button"
                  accessibilityLabel={label}
                  accessibilityState={{ selected, disabled }}
                  className="h-11 flex-1 items-center justify-center"
                >
                  <View className={`h-10 w-10 items-center justify-center rounded-pill ${selected ? 'bg-ink' : ''} ${disabled ? 'opacity-30' : ''}`}>
                    <Text variant="bodyMedium" tone={selected ? 'paper' : 'ink'} maxFontSizeMultiplier={1.2}>
                      {formatDate(parseLocalDate(date), { day: 'numeric' })}
                    </Text>
                  </View>
                </Pressable>
              );
            })}
          </View>
        ))}
      </View>
    </View>
  );
}

/** 12g+ "Açılış tarihi": a month grid in a bottom sheet, no day after today (the server refuses a future day). */
export function OpenedOnPicker({ visible, onClose, onPick, ...rest }: Props) {
  const { t } = useTranslation();
  return (
    <BottomSheet visible={visible} onClose={onClose}>
      {visible ? (
        <View className="gap-3">
          <Body
            {...rest}
            onPick={(day) => {
              onPick(day);
              onClose();
            }}
          />
          <Button variant="secondary" label={t('tripNew.done')} onPress={onClose} />
        </View>
      ) : null}
    </BottomSheet>
  );
}
