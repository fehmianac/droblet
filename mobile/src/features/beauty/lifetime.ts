import type { BeautySubtype, BeautyType } from '@/api/contracts/beauty';
import { parseLocalDate, toIsoDate } from '@/lib/format';

/**
 * Güzellik 2. faz — how long an opened product lasts (the server's BeautyLifetime, mirrored for the form's note,
 * the detail's bar and the fixtures). The server stays the authority: it sends `expiresOn` and `remindOn`.
 */
export function defaultLifetimeMonths(type: BeautyType | null, subtype: BeautySubtype | null): number {
  if (type === 'makeup') {
    if (subtype === 'mascara') return 3;
    if (subtype === 'eyeliner') return 6;
    if (subtype && ['powder', 'blush', 'bronzer', 'highlighter', 'eyeshadow'].includes(subtype)) return 24;
    return 12;
  }
  if (type === 'skincare') return 6;
  if (type === 'fragrance') return 36;
  return 12;
}

/** Short lives are reminded a week ahead, the others two weeks. */
export const leadDays = (months: number) => (months <= 3 ? 7 : 14);

const addMonths = (day: string, months: number) => {
  const d = parseLocalDate(day);
  const target = new Date(d.getFullYear(), d.getMonth() + months, 1);
  const last = new Date(target.getFullYear(), target.getMonth() + 1, 0).getDate();
  return toIsoDate(new Date(target.getFullYear(), target.getMonth(), Math.min(d.getDate(), last)));
};
const addDays = (day: string, days: number) => {
  const d = parseLocalDate(day);
  return toIsoDate(new Date(d.getFullYear(), d.getMonth(), d.getDate() + days));
};

export function expiresOn(openedOn: string | null, months: number): string | null {
  return openedOn ? addMonths(openedOn, months) : null;
}

/** The reminder day: `lead` days before the end, never before today; none once it has run out. */
export function remindOn(openedOn: string | null, months: number, today: string): string | null {
  const end = expiresOn(openedOn, months);
  if (!end || end <= today) return null;
  const day = addDays(end, -leadDays(months));
  return day < today ? today : day;
}

/** Whole days from `today` to `day` (negative = past). */
export function daysUntil(day: string, today: string): number {
  return Math.round((parseLocalDate(day).getTime() - parseLocalDate(today).getTime()) / 86_400_000);
}

/** 0…1: how much of its life the product has used (the detail's bar). */
export function usedShare(openedOn: string, end: string, today: string): number {
  const total = daysUntil(end, openedOn);
  if (total <= 0) return 1;
  return Math.min(1, Math.max(0, daysUntil(today, openedOn) / total));
}
