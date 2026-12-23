import * as Clipboard from 'expo-clipboard';
import { Asset, requestPermissionsAsync } from 'expo-media-library';
import * as Sharing from 'expo-sharing';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Linking, Platform, Share, View, type ViewInstance } from 'react-native';
import { captureRef } from 'react-native-view-shot';

import type { Look } from '@/api/contracts/looks';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { SegmentedControl } from '@/components/ui/SegmentedControl';
import { Text } from '@/components/ui/Text';
import { toast } from '@/components/ui/toast';
import type { ItemsById } from '@/features/looks/LookCover';
import { requestShareUrl } from '@/features/social/share';

import { CARD_SIZE, hasStorePieces, LookShareCard, type ShareFormat } from './LookShareCard';

/** On-screen scale of the card (the captured PNG is the card at full size). */
const PREVIEW_SCALE: Record<ShareFormat, number> = { story: 0.62, post: 0.75 };

type Props = {
  look: Look | null;
  visible: boolean;
  onClose: () => void;
  itemsById: ItemsById;
  /** The text that goes with the picture (name, occasion, pieces). */
  message: string;
};

/**
 * 14d Görsel olarak paylaş (request 2026-12-23 §7): Story 9:16 / Post 4:5, the card preview, "Paylaş" (the system
 * sheet: Instagram, WhatsApp, …), "Galeriye kaydet" (write-only photo access, asked the first time) and, when the
 * look has catalogue pieces, "Linki kopyala" for Instagram (WhatsApp gets the link in the message on iOS).
 */
export function LookShareSheet({ look, visible, onClose, itemsById, message }: Props) {
  const { t } = useTranslation();
  const [format, setFormat] = useState<ShareFormat>('story');
  const [busy, setBusy] = useState<'share' | 'save' | null>(null);
  const [link, setLink] = useState<string | null>(null);
  const card = useRef<ViewInstance>(null);
  const products = look ? hasStorePieces(look) : false;

  // The look's link ("Ürünleri gör") is asked for once per opening, only when there is something to buy.
  useEffect(() => {
    if (!visible || !look || !products) return;
    let alive = true;
    void requestShareUrl({ targetKind: 'look', targetId: look.id }, 'link').then((url) => alive && setLink(url));
    return () => {
      alive = false;
    };
  }, [visible, look, products]);

  const capture = async (): Promise<string> => {
    const size = CARD_SIZE[format];
    return captureRef(card, { format: 'png', quality: 1, result: 'tmpfile', width: size.width * 3, height: size.height * 3 });
  };
  const text = link ? `${message}\n\n${t('lookShare.productsLink', { url: link })}` : message;

  const share = async () => {
    setBusy('share');
    try {
      const uri = await capture();
      if (Platform.OS === 'ios') {
        await Share.share({ url: uri, message: text });
      } else {
        // Android's share intent carries the picture only: the link goes to the clipboard first.
        if (link) {
          await Clipboard.setStringAsync(link);
          toast.info(t('lookShare.linkCopied'));
        }
        await Sharing.shareAsync(uri, { mimeType: 'image/png', dialogTitle: t('lookShare.title') });
      }
    } catch {
      toast.error(t('lookShare.failed'));
    } finally {
      setBusy(null);
    }
  };

  const save = async () => {
    setBusy('save');
    try {
      const permission = await requestPermissionsAsync(true, ['photo']);
      if (!permission.granted) {
        toast.error(t('lookShare.permissionDenied'), { action: { label: t('lookShare.openSettings'), onPress: () => void Linking.openSettings() } });
        return;
      }
      await Asset.create(await capture());
      toast.success(t('lookShare.saved'));
    } catch {
      toast.error(t('lookShare.failed'));
    } finally {
      setBusy(null);
    }
  };

  const copy = async () => {
    if (!link) return;
    await Clipboard.setStringAsync(link);
    toast.success(t('lookShare.linkCopied'));
  };

  const size = CARD_SIZE[format];
  const scale = PREVIEW_SCALE[format];
  return (
    <BottomSheet visible={visible && look !== null} onClose={onClose} title={t('lookShare.title')}>
      {look ? (
        <View className="gap-4" testID="look-share-sheet">
          <SegmentedControl
            segments={[
              { value: 'story', label: t('lookShare.story') },
              { value: 'post', label: t('lookShare.post') },
            ]}
            value={format}
            onChange={setFormat}
            accessibilityLabel={t('lookShare.formatA11y')}
            testID="look-share-format"
          />
          <View className="items-center">
            {/* The card keeps its full size and is scaled for the preview; the capture is the card itself. */}
            <View style={{ width: size.width * scale, height: size.height * scale }} className="overflow-hidden rounded-[12px]">
              <View style={{ transform: [{ scale }], transformOrigin: 'top left' }}>
                <LookShareCard ref={card} look={look} format={format} itemsById={itemsById} />
              </View>
            </View>
          </View>
          <Button label={t('lookShare.share')} onPress={() => void share()} loading={busy === 'share'} disabled={busy !== null} testID="look-share-send" />
          <View className="flex-row gap-2">
            <View className="flex-1">
              <Button variant="secondary" label={t('lookShare.save')} onPress={() => void save()} loading={busy === 'save'} disabled={busy !== null} testID="look-share-save" />
            </View>
            {products && link ? (
              <View className="flex-1">
                <Button variant="secondary" label={t('lookShare.copyLink')} onPress={() => void copy()} disabled={busy !== null} testID="look-share-copy" />
              </View>
            ) : null}
          </View>
          {products && link ? (
            <Text variant="caption" tone="muted" className="text-center">
              {t('lookShare.linkHint')}
            </Text>
          ) : null}
        </View>
      ) : null}
    </BottomSheet>
  );
}
