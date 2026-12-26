import { RefreshCw } from 'lucide-react-native';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';

import { TabBarSpacer } from '@/components/navigation/tabBarOverlap';
import { KID_OCCASIONS, type KidOccasion } from '@/api/contracts/kids';
import { Button } from '@/components/ui/Button';
import { Chip, ChipRow } from '@/components/ui/Chip';
import { Screen } from '@/components/ui/Screen';
import { ScreenState } from '@/components/ui/ScreenState';
import { Text } from '@/components/ui/Text';
import { useKidOutfit } from '@/features/kids/api';
import { ChildHeader, KidImage } from '@/features/kids/parts';
import { useChildMode } from '@/features/kids/useChildMode';

/**
 * Canvas CocukKombin: a rule-based outfit from the server (no AI) for günlük / okul / özel gün, shown as a piece collage.
 * Toys and figures never enter; bags and hair accessories may. No "Üzerimde gör" on a child profile.
 */
export default function ChildOutfitScreen() {
  const { t } = useTranslation();
  const mode = useChildMode();
  const [occasion, setOccasion] = useState<KidOccasion>('school');
  const [seed, setSeed] = useState(0);
  const query = useKidOutfit(mode?.childId ?? '', occasion, seed);
  if (!mode) return null;
  return (
    <Screen bottom={false}>
      <ScrollView contentContainerClassName="gap-4 pb-10">
        <ChildHeader mode={mode} />
        <ChipRow>
          {KID_OCCASIONS.map((o) => (
            <Chip
              key={o}
              testID={`kids-outfit-${o}`}
              label={t(`kids.occasion.${o}`)}
              selected={occasion === o}
              onPress={() => {
                setOccasion(o);
                setSeed(0);
              }}
            />
          ))}
        </ChipRow>
        <ScreenState query={query}>
          {(outfit) => (
            <View className="gap-4 px-gutter">
              {outfit.pieces.length === 0 ? (
                <Text variant="body" tone="muted" className="py-6 text-center">
                  {t('kids.outfit.empty')}
                </Text>
              ) : (
                <View className="flex-row flex-wrap justify-between gap-y-3 rounded-card bg-paper p-3" testID="kids-outfit-collage">
                  {outfit.pieces.map((p) => (
                    <View key={p.id} className="w-[48%] gap-1" testID={`kids-outfit-piece-${p.id}`}>
                      <KidImage item={p} className="h-[130px] w-full rounded-[12px]" />
                      <Text variant="caption" numberOfLines={1}>
                        {p.name}
                      </Text>
                    </View>
                  ))}
                </View>
              )}
              {outfit.missingSlots.length > 0 && outfit.pieces.length > 0 ? (
                <Text variant="caption" tone="muted">
                  {t('kids.outfit.missing', { slots: outfit.missingSlots.map((s) => t(`kids.outfit.slot.${s as 'top' | 'bottom' | 'shoes'}`)).join(', ') })}
                </Text>
              ) : null}
              <Button variant="secondary" icon={RefreshCw} label={t('kids.outfit.another')} onPress={() => setSeed(seed + 1)} testID="kids-outfit-another" />
              <Text variant="caption" tone="muted">
                {t('kids.outfit.toysNote')}
              </Text>
              <Text variant="caption" tone="muted">
                {t('kids.outfit.noTryOn')}
              </Text>
            </View>
          )}
        </ScreenState>
        <TabBarSpacer bar="child" />
      </ScrollView>
    </Screen>
  );
}
