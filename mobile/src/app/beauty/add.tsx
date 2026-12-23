import { router } from 'expo-router';
import { Camera, Images, PencilLine } from 'lucide-react-native';
import { useTranslation } from 'react-i18next';
import { View } from 'react-native';

import { Button } from '@/components/ui/Button';
import { Screen } from '@/components/ui/Screen';
import { ScreenHeader } from '@/components/ui/ScreenHeader';
import { Text } from '@/components/ui/Text';
import { toast } from '@/components/ui/toast';
import { useStartBeauty } from '@/features/beauty/api';
import { deleteLocalPhoto } from '@/features/photos/preparePhoto';
import { usePhotoPicker } from '@/features/photos/usePhotoPicker';
import { ulid } from '@/lib/ids';

/** The product photo is read for text and colour: 1600 px on the long edge is plenty. */
const BEAUTY_PHOTO_EDGE = 1600;

/**
 * 12g Güzellik ürünü ekle (request 2026-12-23 §4): a photo of the product — the camera or the library — goes up and is
 * recognised once (brand, name, type, shade, amount) on the form; "Elle gir" opens the empty form without a photo.
 */
export default function BeautyAddScreen() {
  const { t } = useTranslation();
  const start = useStartBeauty();
  const picker = usePhotoPicker({
    maxEdge: BEAUTY_PHOTO_EDGE,
    onPicked: ([photo]) => {
      if (!photo) return;
      start.mutate(
        { localUri: photo.localUri },
        {
          onSuccess: (draft) => {
            deleteLocalPhoto(photo.localUri);
            router.replace({ pathname: '/beauty/form', params: { id: draft.id } });
          },
          onError: () => toast.error(t('beauty.uploadFailed')),
        },
      );
    },
    onError: () => toast.error(t('beauty.uploadFailed')),
  });

  return (
    <Screen>
      <ScreenHeader leading="close" title={t('beauty.addTitle')} />
      <View className="flex-1 justify-center gap-6 px-gutter">
        <View className="gap-2">
          <Text variant="h2">{t('beauty.addHeading')}</Text>
          <Text variant="body" tone="muted">
            {t('beauty.addBody')}
          </Text>
        </View>
        <View className="gap-2.5">
          <Button icon={Camera} label={t('beauty.takePhoto')} onPress={picker.takePhoto} loading={start.isPending} testID="beauty-add-camera" />
          <Button icon={Images} variant="secondary" label={t('beauty.fromLibrary')} onPress={() => picker.chooseFromLibrary(1)} disabled={start.isPending} testID="beauty-add-library" />
          <Button
            icon={PencilLine}
            variant="text"
            label={t('beauty.manual')}
            onPress={() => router.replace({ pathname: '/beauty/form', params: { id: ulid(), isNew: '1' } })}
            disabled={start.isPending}
            testID="beauty-add-manual"
          />
        </View>
      </View>
      {picker.sheet}
    </Screen>
  );
}
