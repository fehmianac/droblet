import { router, useLocalSearchParams } from 'expo-router';
import { CircleAlert } from 'lucide-react-native';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  KID_CATEGORIES,
  KID_LIMITS,
  KID_OCCASIONS,
  KID_SUBTYPES,
  isShareable,
  takesOccasion,
  takesSeries,
  type KidCategory,
  type KidItem,
  type KidItemFields,
  type KidItemField,
  type KidOccasion,
} from '@/api/contracts/kids';
import { ApiError } from '@/api/errors';
import { ToggleRow } from '@/components/blocks/rows';
import { AiProgressLines } from '@/components/ui/ai';
import { Button } from '@/components/ui/Button';
import { Chip, ChipWrap } from '@/components/ui/Chip';
import { Icon } from '@/components/ui/Icon';
import { KeyboardAvoider } from '@/components/ui/KeyboardAvoider';
import { Screen } from '@/components/ui/Screen';
import { ScreenHeader } from '@/components/ui/ScreenHeader';
import { Text } from '@/components/ui/Text';
import { TextField } from '@/components/ui/TextField';
import { toast } from '@/components/ui/toast';
import { useKidItem, useSaveKidItem } from '@/features/kids/api';
import { KidImage } from '@/features/kids/parts';
import { useChildMode } from '@/features/kids/useChildMode';
import { ulid } from '@/lib/ids';

type Form = { category: KidCategory | null; subtype: string | null; occasions: KidOccasion[]; name: string; brand: string; series: string; ageMin: string; shared: boolean };

const EMPTY: Form = { category: null, subtype: null, occasions: [], name: '', brand: '', series: '', ageMin: '', shared: false };

function formOf(item: KidItem | null | undefined): Form {
  if (!item) return EMPTY;
  return {
    category: item.category,
    subtype: item.subtype,
    occasions: item.occasions,
    name: item.name ?? '',
    brand: item.brand ?? '',
    series: item.series ?? '',
    ageMin: item.ageMin === null ? '' : String(item.ageMin),
    shared: item.shared,
  };
}

const clean = (v: string) => (v.trim() === '' ? null : v.trim());

/** The saved fields: a sub-type, occasion, series and age belong only to the categories that take them. */
export function kidFieldsOf(form: Form): KidItemFields {
  const c = form.category;
  const age = form.ageMin.trim() === '' ? null : Number(form.ageMin);
  return {
    category: c,
    subtype: c && KID_SUBTYPES[c]?.includes(form.subtype ?? '') ? form.subtype : null,
    occasions: takesOccasion(c) ? form.occasions : [],
    name: clean(form.name),
    brand: clean(form.brand),
    series: takesSeries(c) ? clean(form.series) : null,
    ageMin: c === 'cosmetics' && age !== null && Number.isInteger(age) ? age : null,
    shared: isShareable(c) ? form.shared : false,
  };
}

/**
 * Canvas CocukEkle B / C: while the photo is read the screen says so; then the form with what was recognised (unsure
 * fields marked), or the refusal when a person was in the photo (already deleted on the server). Also the edit form.
 */
export default function ChildItemFormScreen() {
  const { t } = useTranslation();
  const insets = useSafeAreaInsets();
  const mode = useChildMode();
  const childId = mode?.childId ?? '';
  const { id = '', isNew } = useLocalSearchParams<{ id: string; isNew?: string }>();
  const query = useKidItem(childId, id, { isNew: isNew === '1' });
  const save = useSaveKidItem(childId);
  const item = query.data ?? null;
  const [form, setForm] = useState<Form | null>(null);
  const [error, setError] = useState<string | null>(null);
  const recognizing = item?.status === 'recognizing';
  const loaded = isNew === '1' || (query.isFetched && !recognizing);
  if (form === null && loaded) setForm(formOf(item));
  const current = form ?? EMPTY;
  const set = (patch: Partial<Form>) => {
    setForm({ ...current, ...patch });
    setError(null);
  };
  const flagged = (field: KidItemField) => item?.flaggedFields.includes(field) === true;
  const label = (text: string, field?: KidItemField) => (field && flagged(field) ? `${text} · ${t('kids.form.unsure')}` : text);
  const done = () => (router.canGoBack() ? router.back() : router.replace('/child'));

  if (recognizing || !loaded) {
    return (
      <Screen>
        <ScreenHeader leading="close" title={t('kids.form.title')} />
        <View className="flex-1 items-center justify-center gap-6 px-gutter" testID="kids-recognizing">
          {item ? <KidImage item={item} className="h-[180px] w-[148px] rounded-[16px]" glyph={64} /> : null}
          <AiProgressLines align="center" lines={[t('kids.form.reading'), t('kids.form.readingHint')]} />
        </View>
      </Screen>
    );
  }

  if (item?.failure === 'personInPhoto' && !item.saved) {
    return (
      <Screen>
        <ScreenHeader leading="close" title={t('kids.form.title')} />
        <View className="flex-1 justify-center gap-5 px-gutter" testID="kids-person-refused">
          <Icon icon={CircleAlert} size={36} />
          <View className="gap-2">
            <Text variant="h2">{t('kids.person.title')}</Text>
            <Text variant="body" tone="muted">
              {t('kids.person.body')}
            </Text>
          </View>
          <View className="gap-2">
            <Button label={t('kids.person.retake')} onPress={done} testID="kids-person-retake" />
            <Button variant="text" label={t('kids.person.manual')} onPress={() => router.replace({ pathname: '/child/form', params: { id: ulid(), isNew: '1' } })} />
          </View>
        </View>
      </Screen>
    );
  }

  const submit = () => {
    if (!current.category) return setError(t('kids.form.categoryRequired'));
    if (!clean(current.name)) return setError(t('kids.form.nameRequired'));
    if (current.category === 'cosmetics' && current.ageMin.trim() === '') return setError(t('kids.form.ageRequired'));
    save.mutate(
      { id, fields: kidFieldsOf(current), baseVersion: item?.saved ? item.version : undefined },
      {
        onSuccess: () => {
          toast.success(t(item?.saved ? 'kids.form.updated' : 'kids.form.added'));
          done();
        },
        onError: (e) => {
          const code = e instanceof ApiError ? e.code : null;
          if (code === 'kid_cosmetic_age_mismatch') return setError(t('kids.form.ageMismatch'));
          if (code === 'kid_item_limit_reached') return setError(t('kids.form.limit'));
          toast.error(t('kids.form.saveFailed'));
        },
      },
    );
  };

  const c = current.category;
  const subtypes = c ? KID_SUBTYPES[c] : undefined;
  return (
    <Screen>
      <ScreenHeader leading="close" title={t('kids.form.title')} />
      <KeyboardAvoider>
        <ScrollView contentContainerClassName="gap-4 px-gutter pb-6" keyboardShouldPersistTaps="handled">
          {item?.imageUrl || item?.status === 'failed' ? (
            <View className="flex-row items-start gap-3.5">
              {item.imageUrl ? <KidImage item={item} className="h-[128px] w-[104px] rounded-[12px]" /> : null}
              <Text variant="caption" tone="muted" className="flex-1" testID="kids-form-note">
                {t(item.status === 'failed' ? 'kids.form.notRecognized' : 'kids.form.recognized')}
              </Text>
            </View>
          ) : null}
          <View className="gap-1.5">
            <Text variant="label">{label(t('kids.form.category'), 'category')}</Text>
            <ChipWrap>
              {KID_CATEGORIES.map((k) => (
                <Chip key={k} testID={`kids-form-category-${k}`} label={t(`kids.categoryName.${k}`)} selected={c === k} onPress={() => set({ category: k, subtype: null })} />
              ))}
            </ChipWrap>
          </View>
          {subtypes ? (
            <View className="gap-1.5">
              <Text variant="label">{t('kids.form.subtype')}</Text>
              <ChipWrap>
                {subtypes.map((s) => (
                  <Chip
                    key={s}
                    testID={`kids-form-subtype-${s}`}
                    label={t(`kids.subtype.${s as 'top'}`)}
                    selected={current.subtype === s}
                    onPress={() => set({ subtype: current.subtype === s ? null : s })}
                  />
                ))}
              </ChipWrap>
            </View>
          ) : null}
          <TextField testID="kids-form-name" label={label(t('kids.form.name'), 'name')} value={current.name} onChangeText={(v) => set({ name: v })} maxLength={KID_LIMITS.name} />
          <TextField testID="kids-form-brand" label={label(t('kids.form.brand'), 'brand')} value={current.brand} onChangeText={(v) => set({ brand: v })} maxLength={KID_LIMITS.brand} />
          {takesSeries(c) ? (
            <TextField testID="kids-form-series" label={label(t('kids.form.series'), 'series')} value={current.series} onChangeText={(v) => set({ series: v })} maxLength={KID_LIMITS.series} />
          ) : null}
          {takesOccasion(c) ? (
            <View className="gap-1.5">
              <Text variant="label">{t('kids.form.occasions')}</Text>
              <ChipWrap>
                {KID_OCCASIONS.map((o) => (
                  <Chip
                    key={o}
                    testID={`kids-form-occasion-${o}`}
                    label={t(`kids.occasion.${o}`)}
                    selected={current.occasions.includes(o)}
                    onPress={() => set({ occasions: current.occasions.includes(o) ? current.occasions.filter((x) => x !== o) : [...current.occasions, o] })}
                  />
                ))}
              </ChipWrap>
            </View>
          ) : null}
          {c === 'cosmetics' ? (
            <TextField
              testID="kids-form-age"
              label={label(t('kids.form.ageMin'), 'ageMin')}
              hint={t('kids.form.ageMinHint')}
              value={current.ageMin}
              onChangeText={(v) => set({ ageMin: v.replace(/\D/g, '').slice(0, 2) })}
              keyboardType="number-pad"
              maxLength={2}
            />
          ) : null}
          {isShareable(c) ? (
            <View className="rounded-card border border-line bg-paper">
              <ToggleRow first label={t('kids.form.share')} value={current.shared} onChange={(shared) => set({ shared })} />
            </View>
          ) : null}
          {error ? (
            <Text variant="caption" tone="danger" accessibilityRole="alert" testID="kids-form-error">
              {error}
            </Text>
          ) : null}
        </ScrollView>
        <View className="px-gutter pt-2" style={{ paddingBottom: Math.max(insets.bottom, 16) + 8 }}>
          <Button testID="kids-form-save" label={t(item?.saved ? 'kids.form.saveEdit' : 'kids.form.save')} onPress={submit} loading={save.isPending} />
        </View>
      </KeyboardAvoider>
    </Screen>
  );
}
