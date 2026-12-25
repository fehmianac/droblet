import { router, useLocalSearchParams } from 'expo-router';
import { Calendar } from 'lucide-react-native';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Pressable, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  BEAUTY_LIMITS,
  BEAUTY_TYPES,
  LIFETIME_CHOICES,
  subtypesOf,
  type BeautyField,
  type BeautyFields,
  type BeautyItem,
  type BeautySubtype,
  type BeautyType,
} from '@/api/contracts/beauty';
import { AiProgressLines } from '@/components/ui/ai';
import { Icon } from '@/components/ui/Icon';
import { Button } from '@/components/ui/Button';
import { Chip, ChipWrap } from '@/components/ui/Chip';
import { KeyboardAvoider } from '@/components/ui/KeyboardAvoider';
import { Screen } from '@/components/ui/Screen';
import { ScreenHeader } from '@/components/ui/ScreenHeader';
import { Text } from '@/components/ui/Text';
import { TextField } from '@/components/ui/TextField';
import { toast } from '@/components/ui/toast';
import { useBeautyItem, useSaveBeauty } from '@/features/beauty/api';
import { defaultLifetimeMonths, leadDays } from '@/features/beauty/lifetime';
import { OpenedOnPicker } from '@/features/beauty/OpenedOnPicker';
import { BeautyImage, ShadeDot } from '@/features/beauty/parts';
import { todayIso } from '@/features/trips/DateRangePicker';
import { formatDate, parseLocalDate } from '@/lib/format';

type Form = {
  brand: string;
  name: string;
  type: BeautyType | null;
  subtype: BeautySubtype | null;
  shadeName: string;
  shadeHex: string | null;
  amount: string;
  openedOn: string | null;
  /** null = the type's default. */
  lifetimeMonths: number | null;
};

const EMPTY: Form = { brand: '', name: '', type: null, subtype: null, shadeName: '', shadeHex: null, amount: '', openedOn: null, lifetimeMonths: null };

function formOf(item: BeautyItem | null | undefined): Form {
  if (!item) return EMPTY;
  return {
    brand: item.brand ?? '',
    name: item.name ?? '',
    type: item.type,
    subtype: item.subtype,
    shadeName: item.shadeName ?? '',
    shadeHex: item.shadeHex,
    amount: item.amount ?? '',
    openedOn: item.openedOn,
    lifetimeMonths: item.lifetimeMonths,
  };
}

const clean = (v: string) => (v.trim() === '' ? null : v.trim());

/** The saved fields: a shade belongs to makeup only, a sub-type to makeup and fragrance (one of the type's own). */
export function fieldsOf(form: Form): BeautyFields {
  const makeup = form.type === 'makeup';
  return {
    brand: clean(form.brand),
    name: clean(form.name),
    type: form.type,
    subtype: form.subtype && subtypesOf(form.type).includes(form.subtype) ? form.subtype : null,
    shadeName: makeup ? clean(form.shadeName) : null,
    shadeHex: makeup ? form.shadeHex : null,
    amount: clean(form.amount),
    openedOn: form.openedOn,
    lifetimeMonths: form.lifetimeMonths,
  };
}

/**
 * 12g Güzellik ürünü (request 2026-12-23 §4): while the photo is read the screen says so; then the form with what was
 * recognised (unsure fields marked) or empty when recognition failed. "Güzellik çantama ekle" saves it into the bag.
 * Also the edit form of 11g ("Düzenle").
 */
export default function BeautyFormScreen() {
  const { t } = useTranslation();
  const insets = useSafeAreaInsets();
  const { id = '', isNew } = useLocalSearchParams<{ id: string; isNew?: string }>();
  const query = useBeautyItem(id, { isNew: isNew === '1' });
  const save = useSaveBeauty();
  const item = query.data ?? null;
  const [form, setForm] = useState<Form | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [pickDate, setPickDate] = useState(false);
  const today = todayIso();

  const recognizing = item?.status === 'recognizing';
  const loaded = isNew === '1' || (query.isFetched && !recognizing);
  // Fill once, when the product (or its recognition) is here — render-time adjustment, no effect.
  if (form === null && loaded) setForm(formOf(item));
  const current = form ?? EMPTY;
  const set = (patch: Partial<Form>) => {
    setForm({ ...current, ...patch });
    setError(null);
  };
  const flagged = (field: BeautyField) => item?.flaggedFields.includes(field) === true && form !== null;
  type LabelKey = 'beauty.brand' | 'beauty.name' | 'beauty.typeLabel' | 'beauty.shade' | 'beauty.amount';
  const label = (key: LabelKey, field?: BeautyField) => (field && flagged(field) ? `${t(key)} · ${t('beauty.unsure')}` : t(key));

  const submit = () => {
    if (!current.type) return setError(t('beauty.typeRequired'));
    if (!clean(current.brand) && !clean(current.name)) return setError(t('beauty.nameRequired'));
    save.mutate(
      { id, fields: fieldsOf(current), baseVersion: item?.saved ? item.version : undefined },
      {
        onSuccess: () => {
          toast.success(t(item?.saved ? 'beauty.updated' : 'beauty.added'));
          if (item?.saved && router.canGoBack()) router.back();
          else router.dismissTo('/wardrobe/beauty');
        },
        onError: () => toast.error(t('beauty.saveFailed')),
      },
    );
  };

  if (recognizing || !loaded) {
    return (
      <Screen>
        <ScreenHeader leading="close" title={t('beauty.formTitle')} />
        <View className="flex-1 items-center justify-center gap-6 px-gutter" testID="beauty-recognizing">
          {item ? <BeautyImage item={item} className="h-[180px] w-[148px] rounded-[16px]" glyph={64} /> : null}
          <AiProgressLines align="center" lines={[t('beauty.reading'), t('beauty.readingShade')]} />
        </View>
      </Screen>
    );
  }

  const makeup = current.type === 'makeup';
  const subtypes = subtypesOf(current.type);
  const defaultMonths = defaultLifetimeMonths(current.type, current.subtype);
  const months = current.lifetimeMonths ?? defaultMonths;
  const kindName = current.subtype ? t(`beauty.subtype.${current.subtype}`) : current.type ? t(`beauty.type.${current.type}`) : null;
  const openedText = current.openedOn ? formatDate(parseLocalDate(current.openedOn), { day: 'numeric', month: 'long', year: 'numeric' }) : t('beauty.openedOnPick');
  return (
    <Screen>
      <ScreenHeader leading="close" title={t('beauty.formTitle')} />
      <KeyboardAvoider>
        <ScrollView contentContainerClassName="gap-4 px-gutter pb-6" keyboardShouldPersistTaps="handled">
          {item?.imageUrl || item?.status === 'failed' ? (
            <View className="flex-row items-start gap-3.5">
              {item.imageUrl ? <BeautyImage item={item} className="h-[128px] w-[104px] rounded-[12px]" /> : null}
              <Text variant="caption" tone="muted" className="flex-1" testID="beauty-form-note">
                {t(item.status === 'failed' ? 'beauty.notRecognized' : 'beauty.recognized')}
              </Text>
            </View>
          ) : null}
          <TextField testID="beauty-brand" label={label('beauty.brand', 'brand')} value={current.brand} onChangeText={(v) => set({ brand: v })} maxLength={BEAUTY_LIMITS.brand} />
          <TextField testID="beauty-name" label={label('beauty.name', 'name')} value={current.name} onChangeText={(v) => set({ name: v })} maxLength={BEAUTY_LIMITS.name} />
          <View className="gap-1.5">
            <Text variant="label">{label('beauty.typeLabel', 'type')}</Text>
            <ChipWrap>
              {BEAUTY_TYPES.map((type) => (
                <Chip key={type} testID={`beauty-type-${type}`} label={t(`beauty.type.${type}`)} selected={current.type === type} onPress={() => set({ type })} />
              ))}
            </ChipWrap>
            {subtypes.length > 0 ? (
              <ChipWrap>
                {subtypes.map((subtype) => (
                  <Chip
                    key={subtype}
                    testID={`beauty-subtype-${subtype}`}
                    label={t(`beauty.subtype.${subtype}`)}
                    selected={current.subtype === subtype}
                    onPress={() => set({ subtype: current.subtype === subtype ? null : subtype })}
                  />
                ))}
              </ChipWrap>
            ) : null}
          </View>
          <View className="flex-row gap-2.5">
            {makeup ? (
              <View className="flex-[1.4] flex-row items-end gap-2">
                {current.shadeHex ? (
                  <View className="h-field justify-center">
                    <ShadeDot hex={current.shadeHex} size={28} />
                  </View>
                ) : null}
                <View className="flex-1">
                  <TextField testID="beauty-shade" label={label('beauty.shade', 'shade')} value={current.shadeName} onChangeText={(v) => set({ shadeName: v })} maxLength={BEAUTY_LIMITS.shadeName} />
                </View>
              </View>
            ) : null}
            <View className="flex-1">
              <TextField
                testID="beauty-amount"
                label={label('beauty.amount', 'amount')}
                value={current.amount}
                onChangeText={(v) => set({ amount: v })}
                maxLength={BEAUTY_LIMITS.amount}
                placeholder={t('beauty.amountPlaceholder')}
              />
            </View>
          </View>
          <View className="gap-2.5 pt-1" testID="beauty-lifetime">
            <Text variant="eyebrow" accessibilityRole="header">
              {t('beauty.lifetimeEyebrow')}
            </Text>
            <View className="gap-1.5">
              <Text variant="label">{t('beauty.openedOn')}</Text>
              <View className="flex-row items-center gap-2">
                <Pressable
                  testID="beauty-opened-on"
                  onPress={() => setPickDate(true)}
                  accessibilityRole="button"
                  accessibilityLabel={t('beauty.openedOnA11y', { value: openedText })}
                  className="h-field flex-1 flex-row items-center gap-2 rounded-field border border-line bg-paper px-3.5 active:opacity-80"
                >
                  <Icon icon={Calendar} size={17} tone="muted" />
                  <Text variant="body" tone={current.openedOn ? 'ink' : 'muted'} numberOfLines={1} className="flex-1">
                    {openedText}
                  </Text>
                </Pressable>
                {current.openedOn === today ? (
                  <Chip testID="beauty-opened-clear" label={t('beauty.openedOnClear')} onPress={() => set({ openedOn: null })} />
                ) : (
                  <Chip testID="beauty-opened-today" label={t('beauty.openedToday')} onPress={() => set({ openedOn: today })} />
                )}
              </View>
            </View>
            <View className="gap-1.5">
              <Text variant="label">{t('beauty.lifetime')}</Text>
              <ChipWrap>
                {LIFETIME_CHOICES.map((choice) => (
                  <Chip
                    key={choice}
                    testID={`beauty-lifetime-${choice}`}
                    label={t('beauty.months', { count: choice })}
                    selected={months === choice}
                    // The type's default is kept as "default" (null), so a later type change moves it along.
                    onPress={() => set({ lifetimeMonths: choice === defaultMonths ? null : choice })}
                  />
                ))}
              </ChipWrap>
              <Text variant="caption" tone="muted" testID="beauty-lifetime-note">
                {current.openedOn
                  ? kindName
                    ? t('beauty.lifetimeNote', { type: kindName, count: defaultMonths, days: leadDays(months) })
                    : t('beauty.lifetimeNoteNoType', { count: defaultMonths, days: leadDays(months) })
                  : t('beauty.lifetimeNoDate')}
              </Text>
            </View>
          </View>
          {error ? (
            <Text variant="caption" tone="danger" accessibilityRole="alert" testID="beauty-form-error">
              {error}
            </Text>
          ) : null}
        </ScrollView>
        <View className="px-gutter pt-2" style={{ paddingBottom: Math.max(insets.bottom, 16) + 8 }}>
          <Button testID="beauty-save" label={t(item?.saved ? 'beauty.saveEdit' : 'beauty.save')} onPress={submit} loading={save.isPending} />
        </View>
      </KeyboardAvoider>
      <OpenedOnPicker visible={pickDate} value={current.openedOn} today={today} onPick={(day) => set({ openedOn: day })} onClose={() => setPickDate(false)} />
    </Screen>
  );
}
