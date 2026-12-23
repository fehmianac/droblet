import { useTranslation } from 'react-i18next';
import { View } from 'react-native';

import { Chip } from '@/components/ui/Chip';
import { Text } from '@/components/ui/Text';
import { useSetBrandFollow } from '@/features/store/mutations';
import { useBrandFollows } from '@/features/store/queries';

import { BrandAvatar } from './BrandAvatar';

/**
 * 22c "Markayı takip et" (canvas UrunMarkaTakip): the product card's shortcut into Markalarım — the same list as the
 * Profil screen and the onboarding step. Optimistic and queued offline; the toast says what it did.
 */
export function BrandFollowRow({ brandId, brandName, logoUrl }: { brandId: string; brandName: string; logoUrl?: string | null }) {
  const { t } = useTranslation();
  const follows = useBrandFollows();
  const setFollow = useSetBrandFollow();
  const on = follows.data?.brandIds.includes(brandId) ?? false;
  return (
    <View className="flex-row items-center gap-2.5 rounded-card border border-feed-line bg-paper py-2 pl-2.5 pr-2" testID="product.brandFollow">
      <BrandAvatar name={brandName} logoUrl={logoUrl} />
      <View className="flex-1 gap-px">
        <Text variant="bodyMedium" className="text-[13.5px]" numberOfLines={1}>
          {brandName}
        </Text>
        <Text variant="caption" tone="muted" numberOfLines={1}>
          {t(on ? 'brands.product.followingHint' : 'brands.product.followHint')}
        </Text>
      </View>
      <Chip
        label={t(on ? 'brands.following' : 'brands.product.follow')}
        selected={on}
        disabled={follows.isPending}
        onPress={() => setFollow(brandId, !on, brandName)}
        accessibilityLabel={t(on ? 'brands.unfollowA11y' : 'brands.followA11y', { brand: brandName })}
        testID="product.brandFollow.toggle"
      />
    </View>
  );
}
