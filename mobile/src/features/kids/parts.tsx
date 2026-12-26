import { router } from 'expo-router';
import { ChevronDown, Delete, Lock, Plus } from 'lucide-react-native';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Pressable, StyleSheet, View } from 'react-native';
import Svg, { Circle, Ellipse, Path } from 'react-native-svg';

import type { KidAvatar as KidAvatarKind, KidCategory, KidItem } from '@/api/contracts/kids';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { GlassSurface, useLiquidGlass } from '@/components/ui/GlassSurface';
import { Icon } from '@/components/ui/Icon';
import { PlaceholderImage } from '@/components/ui/PlaceholderImage';
import { Text } from '@/components/ui/Text';
import { useAppLanguage } from '@/i18n/useAppLanguage';
import { suffixed } from '@/lib/trSuffix';
import { kidAvatarTones } from '@/theme/tokens';

import { useKidsState, verifyPin } from './api';
import { childModeStore, type ChildMode } from './mode';

const { ink: INK, espresso: ESP, paper: PAPER, wood: WOOD } = kidAvatarTones;

/** The illustrated avatars of canvas CocukProfilAc: a child profile never has a photo. */
function AvatarArt({ kind }: { kind: KidAvatarKind }) {
  switch (kind) {
    case 'bear':
      return (
        <>
          <Circle cx={14} cy={14} r={6} fill={ESP} />
          <Circle cx={34} cy={14} r={6} fill={ESP} />
          <Circle cx={24} cy={26} r={13} fill={ESP} />
          <Ellipse cx={24} cy={30} rx={6} ry={4.5} fill={WOOD} />
          <Circle cx={19} cy={23} r={1.6} fill={INK} />
          <Circle cx={29} cy={23} r={1.6} fill={INK} />
          <Circle cx={24} cy={28.5} r={1.6} fill={INK} />
        </>
      );
    case 'bunny':
      return (
        <>
          <Ellipse cx={18} cy={12} rx={3.6} ry={9} fill={PAPER} />
          <Ellipse cx={30} cy={12} rx={3.6} ry={9} fill={PAPER} />
          <Circle cx={24} cy={28} r={11.5} fill={PAPER} />
          <Circle cx={20} cy={26} r={1.5} fill={INK} />
          <Circle cx={28} cy={26} r={1.5} fill={INK} />
          <Path d="M22.5 30.5h3l-1.5 1.5z" fill={ESP} />
        </>
      );
    case 'fox':
      return (
        <>
          <Path d="M10 12l9 6h10l9-6-3 15-11 9-11-9z" fill={ESP} />
          <Path d="M16 27l8 9 8-9-8 1z" fill={PAPER} />
          <Circle cx={19} cy={24} r={1.5} fill={INK} />
          <Circle cx={29} cy={24} r={1.5} fill={INK} />
          <Circle cx={24} cy={33} r={1.4} fill={INK} />
        </>
      );
    case 'whale':
      return (
        <>
          <Path d="M8 27c0-7 7-12 15-12s15 5 15 11c0 4-2 6-5 7l4 4h-6l-2-3c-2 .5-4 .5-6 .5-9 0-15-3-15-7.5z" fill={ESP} />
          <Path d="M10 30c3 3 8 4 13 4s8-1 10-3" fill="none" stroke={PAPER} strokeWidth={2} strokeLinecap="round" />
          <Circle cx={17} cy={24} r={1.5} fill={PAPER} />
          <Path d="M22 14c0-3 1-5 2-6M24 14c1-2 3-3 5-3" fill="none" stroke={WOOD} strokeWidth={1.8} strokeLinecap="round" />
        </>
      );
    case 'star':
      return (
        <>
          <Path d="M24 8l4.6 9.6 10.4 1.4-7.6 7.2 1.9 10.3L24 31.6l-9.3 4.9 1.9-10.3L9 19l10.4-1.4z" fill={ESP} stroke={ESP} strokeWidth={2} strokeLinejoin="round" />
          <Circle cx={21} cy={22} r={1.3} fill={PAPER} />
          <Circle cx={27} cy={22} r={1.3} fill={PAPER} />
          <Path d="M21.5 26c1.5 1.3 3.5 1.3 5 0" fill="none" stroke={PAPER} strokeWidth={1.4} strokeLinecap="round" />
        </>
      );
    case 'cloud':
      return (
        <>
          <Path d="M14 34a7 7 0 0 1-.5-14 9 9 0 0 1 17.2-2.5A7.5 7.5 0 1 1 34 34z" fill={PAPER} />
          <Circle cx={20} cy={27} r={1.5} fill={INK} />
          <Circle cx={28} cy={27} r={1.5} fill={INK} />
          <Path d="M22 30.5c1.2 1 2.8 1 4 0" fill="none" stroke={INK} strokeWidth={1.3} strokeLinecap="round" />
        </>
      );
  }
}

export function KidAvatar({ kind, size = 48, ring = false, label }: { kind: KidAvatarKind; size?: number; ring?: boolean; label?: string }) {
  return (
    <View
      accessible={Boolean(label)}
      accessibilityRole={label ? 'image' : undefined}
      accessibilityLabel={label}
      className={`items-center justify-center overflow-hidden rounded-full bg-sand ${ring ? 'border-2 border-ink' : ''}`}
      style={{ width: size, height: size }}
    >
      <Svg width={size} height={size} viewBox="0 0 48 48">
        <AvatarArt kind={kind} />
      </Svg>
    </View>
  );
}

/** The item drawings of the canvas (stroke outlines on sand) for a piece without a photo. */
const DRAWING: Record<string, string> = {
  top: 'M8 3 3 6l2 4 3-1v12h8V9l3 1 2-4-5-3c-.5 1.5-2 2.5-4 2.5S8.5 4.5 8 3z',
  dress: 'M9 2.5h6l-1 5.5 4.5 13h-13L10 8z',
  bottom: 'M7 5h10l3 15H4zM7 8h10',
  shoes: 'M3 16c0-2 .8-4.5 2-6.5l3 1c1 2 3 3 6 3l5 1c1.2.3 2 1.2 2 2.3V18H3z',
  bag: 'M5 9h14l-1.2 11H6.2zM9 9V7a3 3 0 0 1 6 0v2',
  backpack: 'M6 9a6 6 0 0 1 12 0v11H6zM9 4.5V3h6v1.5M9 14h6v6M9 20v-6',
  plush: 'M7.5 8.5a2.3 2.3 0 1 1 2.6-2.8M16.5 8.5a2.3 2.3 0 1 0-2.6-2.8M5.5 13a6.5 6.5 0 0 1 13 0v1a6.5 6.5 0 0 1-13 0zM10 12.5h.01M14 12.5h.01M10.5 16h3',
  figure: 'M8 3l1.6 4.5M16 3l-1.6 4.5M6.5 12a5.5 5.5 0 0 1 11 0v2h-11zM8 14h8v7H8zM10 11.5h.01M14 11.5h.01M10.5 13h3',
  hairAccessory: 'M12 12 4.5 7.5v9zM12 12l7.5-4.5v9zM10.8 10.8h2.4v2.4h-2.4z',
  cosmetics: 'M9 8h6v13H9zM10 8V5h4v3M8 3h8',
};

function drawingOf(category: KidCategory | null, subtype: string | null): string {
  if (category === 'clothing') return DRAWING[subtype === 'dress' ? 'dress' : subtype === 'bottom' ? 'bottom' : 'top']!;
  if (category === 'bag' && subtype === 'backpack') return DRAWING.backpack!;
  return DRAWING[category ?? 'plush'] ?? DRAWING.plush!;
}

export function KidImage({
  item,
  className,
  glyph = 56,
}: {
  item: Pick<KidItem, 'imageUrl' | 'category' | 'subtype'>;
  className: string;
  glyph?: number;
}) {
  if (item.imageUrl) return <PlaceholderImage uri={item.imageUrl} className={className} />;
  return (
    <View className={`items-center justify-center bg-sand ${className}`}>
      <Svg width={glyph} height={glyph} viewBox="0 0 24 24" fill="none" stroke={INK} strokeWidth={1.1} strokeLinecap="round" strokeLinejoin="round" opacity={0.55}>
        <Path d={drawingOf(item.category, item.subtype)} />
      </Svg>
    </View>
  );
}

/** "Defne'nin" (TR genitive) / "Defne's" — the owner part of "Defne'nin dolabı". */
export function useOwner() {
  const language = useAppLanguage();
  return (name: string) => (language === 'tr' ? suffixed(name, 'genitive', 'tr') : name);
}

/** "Kıyafet ve ayakkabı · Okul", "Pop Mart · The Monsters". */
export function useKidLine() {
  const { t } = useTranslation();
  return (item: Pick<KidItem, 'category' | 'occasions' | 'brand' | 'series'>) => {
    if (item.category === 'clothing' || item.category === 'shoes')
      return [t('kids.filter.wear'), ...item.occasions.map((o) => t(`kids.occasion.${o}`))].join(' · ');
    if (item.series) return [item.brand, item.series].filter(Boolean).join(' · ');
    return [item.brand, item.category ? t(`kids.categoryName.${item.category}`) : null].filter(Boolean).join(' · ');
  };
}

const KEYS = ['1', '2', '3', '4', '5', '6', '7', '8', '9', '', '0', 'del'] as const;

/**
 * Canvas CocukEbeveynPin: "Ebeveyn moduna dön" — four dots and a keypad. The PIN is checked on the server; a wrong one
 * says how many tries are left, five wrong lock it for a while. `onVerified` runs after the right PIN.
 */
export function PinSheet({ visible, onClose, owner, onVerified }: { visible: boolean; onClose: () => void; owner: string; onVerified: () => void }) {
  const { t } = useTranslation();
  const [pin, setPin] = useState('');
  const [message, setMessage] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const close = () => {
    setPin('');
    setMessage(null);
    onClose();
  };

  const press = async (key: (typeof KEYS)[number]) => {
    if (busy || key === '') return;
    if (key === 'del') return setPin(pin.slice(0, -1));
    const next = `${pin}${key}`.slice(0, 4);
    setPin(next);
    setMessage(null);
    if (next.length < 4) return;
    setBusy(true);
    try {
      const answer = await verifyPin(next);
      if (answer.ok) {
        setPin('');
        onVerified();
        return;
      }
      setPin('');
      setMessage(answer.locked ? t('kids.pin.locked') : t('kids.pin.wrong', { count: answer.attemptsLeft }));
    } catch {
      setPin('');
      setMessage(t('kids.pin.failed'));
    } finally {
      setBusy(false);
    }
  };

  return (
    <BottomSheet visible={visible} onClose={close} title={t('kids.pin.title')}>
      <View className="items-center gap-4" testID="kids-pin-sheet">
        <Text variant="body" tone="muted" className="text-center">
          {t('kids.pin.body', { owner })}
        </Text>
        <View className="flex-row gap-3.5" accessibilityLabel={t('kids.pin.entered', { count: pin.length })}>
          {[0, 1, 2, 3].map((i) => (
            <View key={i} className={`h-3.5 w-3.5 rounded-full border border-ink ${i < pin.length ? 'bg-ink' : ''}`} />
          ))}
        </View>
        {message ? (
          <Text variant="caption" tone="danger" accessibilityRole="alert" testID="kids-pin-error">
            {message}
          </Text>
        ) : null}
        <View className="w-full max-w-[280px] flex-row flex-wrap justify-between gap-y-2.5">
          {KEYS.map((key, i) =>
            key === '' ? (
              <View key={`blank-${i}`} className="h-14 w-[30%]" />
            ) : (
              <Pressable
                key={key}
                testID={`kids-pin-key-${key}`}
                onPress={() => void press(key)}
                accessibilityRole="button"
                accessibilityLabel={key === 'del' ? t('kids.pin.delete') : key}
                className="h-14 w-[30%] items-center justify-center rounded-card bg-paper active:opacity-70"
              >
                {key === 'del' ? <Icon icon={Delete} size={22} /> : <Text variant="h3">{key}</Text>}
              </Pressable>
            ),
          )}
        </View>
      </View>
    </BottomSheet>
  );
}

type SwitchTarget = { kind: 'parent' } | { kind: 'new' } | { kind: 'child'; mode: ChildMode };

/**
 * Canvas CocukProfilSec "Kimin dolabı?": the parent's closet, the other child profiles, "Çocuk profili aç". Every way out
 * of this child's closet asks for the parent PIN first. The list comes from the parent's last read (no request).
 */
function SwitcherSheet({ visible, onClose, mode, onPick }: { visible: boolean; onClose: () => void; mode: ChildMode; onPick: (target: SwitchTarget) => void }) {
  const { t } = useTranslation();
  // The parent's last read only: GET v1/tenant/kids is parent-only, so child mode never asks for it.
  const profiles = useKidsState({ enabled: false }).data?.profiles ?? [];
  const row = 'min-h-[56px] flex-row items-center gap-3 border-t border-line py-2 active:opacity-70';
  return (
    <BottomSheet visible={visible} onClose={onClose} title={t('kids.switcher.title')}>
      <View testID="kids-switcher">
        <Pressable testID="kids-switch-parent" onPress={() => onPick({ kind: 'parent' })} accessibilityRole="button" className={row}>
          <View className="h-10 w-10 items-center justify-center rounded-full bg-ink">
            <Icon icon={Lock} size={16} tone="cream" />
          </View>
          <Text variant="bodyMedium" className="flex-1">
            {t('kids.switcher.mine')}
          </Text>
        </Pressable>
        {profiles.map((p) => (
          <Pressable
            key={p.id}
            testID={`kids-switch-${p.id}`}
            disabled={p.id === mode.childId}
            onPress={() => onPick({ kind: 'child', mode: { userId: mode.userId, childId: p.id, name: p.name, avatar: p.avatar } })}
            accessibilityRole="button"
            accessibilityState={{ selected: p.id === mode.childId }}
            className={row}
          >
            <KidAvatar kind={p.avatar} size={40} ring={p.id === mode.childId} />
            <View className="flex-1">
              <Text variant="bodyMedium">{p.name}</Text>
              <Text variant="caption" tone="muted">
                {t('kids.switcher.childLine', { age: t('kids.age', { count: p.age }), count: p.counts.items })}
              </Text>
            </View>
          </Pressable>
        ))}
        <Pressable testID="kids-switch-new" onPress={() => onPick({ kind: 'new' })} accessibilityRole="button" className={row}>
          <View className="h-10 w-10 items-center justify-center rounded-full border border-line">
            <Icon icon={Plus} size={16} />
          </View>
          <Text variant="bodyMedium" className="flex-1">
            {t('kids.newProfile')}
          </Text>
        </Pressable>
        <Text variant="caption" tone="muted" className="pt-3">
          {t('kids.switcher.note')}
        </Text>
      </View>
    </BottomSheet>
  );
}

/**
 * The child-mode header of every child tab (canvas CocukDolap): the avatar, "Defne'nin dolabı" in the serif, and the
 * "Ebeveyn" lock that asks for the parent PIN before leaving (iOS 26+: a glass pill, canvas `GlassYuzenButon`).
 */
export function ChildHeader({ mode, subtitle }: { mode: ChildMode; subtitle?: string }) {
  const { t } = useTranslation();
  const glass = useLiquidGlass();
  const owner = useOwner()(mode.name);
  const [pin, setPin] = useState(false);
  const [switcher, setSwitcher] = useState(false);
  const [target, setTarget] = useState<SwitchTarget>({ kind: 'parent' });
  const leaveTo = async (next: SwitchTarget) => {
    if (next.kind === 'child') {
      await childModeStore.enter(next.mode);
      return;
    }
    await childModeStore.leave();
    // ChildModeHost opens the child profiles once the guards flip; "Çocuk profili aç" goes on to the form.
    if (next.kind === 'new') setTimeout(() => router.push('/kids/new'), 0);
  };
  return (
    <View className="gap-1 px-gutter pb-2 pt-1">
      <View className="flex-row items-center gap-3">
        <KidAvatar kind={mode.avatar} size={40} />
        <Pressable
          testID="kids-switcher-open"
          onPress={() => setSwitcher(true)}
          accessibilityRole="button"
          accessibilityHint={t('kids.switcher.title')}
          className="flex-1 flex-row items-center gap-1 active:opacity-70"
        >
          <Text variant="h2" className="shrink" numberOfLines={1} accessibilityRole="header">
            {t('kids.closetOf', { owner })}
          </Text>
          <Icon icon={ChevronDown} size={18} tone="muted" />
        </Pressable>
        <Pressable
          testID="kids-parent-lock"
          onPress={() => {
            setTarget({ kind: 'parent' });
            setPin(true);
          }}
          accessibilityRole="button"
          accessibilityLabel={t('kids.parentButton')}
          className={`h-10 flex-row items-center gap-1.5 rounded-pill px-3 active:opacity-70 ${glass ? '' : 'border border-line bg-paper'}`}
        >
          {glass ? (
            <GlassSurface glass interactive testID="kids-parent-lock.glass" pointerEvents="none" className="rounded-pill" style={StyleSheet.absoluteFill} />
          ) : null}
          <Icon icon={Lock} size={15} />
          <Text variant="segment">{t('kids.parentButton')}</Text>
        </Pressable>
      </View>
      {subtitle ? (
        <Text variant="caption" tone="muted">
          {subtitle}
        </Text>
      ) : null}
      <PinSheet
        visible={pin}
        onClose={() => setPin(false)}
        owner={owner}
        onVerified={() => {
          setPin(false);
          void leaveTo(target);
        }}
      />
      <SwitcherSheet
        visible={switcher}
        onClose={() => setSwitcher(false)}
        mode={mode}
        onPick={(next) => {
          setSwitcher(false);
          setTarget(next);
          setPin(true);
        }}
      />
    </View>
  );
}
