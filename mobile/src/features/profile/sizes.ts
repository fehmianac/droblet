/**
 * Automatic size (request 2026-12-23 §3.1), the client twin of the server's SizeRules: a piece takes the body-profile
 * size of its category — tops, outerwear and dresses the top size, trousers / jeans / skirts the bottom size, shoes the
 * shoe size — and a product the user's size when it is sold in it, else the nearest one it is sold in (letters by step,
 * numbers by value, a tie to the larger). Bags and accessories take no size.
 */
import type { BodyProfile } from '@/api/contracts';
import type { ProductCategory } from '@/api/contracts/store';

/** The server's letter scale (ClothingSize), smallest first. */
const LETTERS = ['XXS', 'XS', 'S', 'M', 'L', 'XL', 'XXL', 'XXXL'];

export type SizeField = 'top' | 'bottom' | 'shoe' | 'none';

const TOP: readonly ProductCategory[] = ['tshirt', 'shirt', 'blouse', 'knit', 'sweatshirt', 'activewear', 'jacket', 'coat', 'dress', 'swimwear', 'skiwear'];
const BOTTOM: readonly ProductCategory[] = ['trousers', 'jeans', 'skirt', 'shorts'];

export function sizeFieldOf(category: ProductCategory | null | undefined): SizeField {
  if (!category) return 'none';
  if (category === 'shoes') return 'shoe';
  if (BOTTOM.includes(category)) return 'bottom';
  if (TOP.includes(category)) return 'top';
  return 'none';
}

/** The profile's size for a product of this category; null = not stored, or the category takes no size. */
export function profileSizeFor(profile: BodyProfile | null | undefined, category: ProductCategory | null | undefined): string | null {
  if (!profile) return null;
  switch (sizeFieldOf(category)) {
    case 'top':
      return profile.size;
    case 'bottom':
      return profile.bottomSize ?? null;
    case 'shoe':
      return profile.shoeSize ?? null;
    default:
      return null;
  }
}

const NUMBER = /^(?:W|EU\s?)?(\d{2}(?:[.,]5)?)$/i;

function numberOf(size: string): number | null {
  const m = NUMBER.exec(size.trim());
  return m?.[1] ? Number(m[1].replace(',', '.')) : null;
}

function letterIndex(size: string): number {
  const s = size.trim().toUpperCase().replace('2XL', 'XXL').replace('3XL', 'XXXL').replace('2XS', 'XXS');
  return LETTERS.indexOf(s);
}

function rank(size: string): { kind: 0 | 1; value: number } | null {
  const i = letterIndex(size);
  if (i >= 0) return { kind: 0, value: i };
  const n = numberOf(size);
  return n === null ? null : { kind: 1, value: n };
}

/**
 * The size to preselect from a product's sizes: the wanted one when offered (in the product's spelling), else the
 * nearest comparable one, else null; a one-size product its only size. A product without a size list has nothing to pick.
 */
export function pickSize(offered: readonly string[], wanted: string | null | undefined): string | null {
  if (offered.length === 1) {
    const only = offered[0] ?? null;
    if (!wanted || !only) return only;
  }
  if (!wanted || offered.length === 0) return null;
  const w = wanted.trim();
  const wn = numberOf(w);
  const exact = offered.find((s) => s.trim().toUpperCase() === w.toUpperCase() || (wn !== null && numberOf(s) === wn));
  if (exact) return exact;
  const target = rank(w);
  if (!target) return offered.length === 1 ? (offered[0] ?? null) : null;
  let best: { size: string; distance: number; value: number } | null = null;
  for (const size of offered) {
    const r = rank(size);
    if (!r || r.kind !== target.kind) continue;
    const distance = Math.abs(r.value - target.value);
    if (!best || distance < best.distance || (distance === best.distance && r.value > best.value)) best = { size, distance, value: r.value };
  }
  return best?.size ?? (offered.length === 1 ? (offered[0] ?? null) : null);
}

/** Bottom size: a letter size or a whole number 24–60 (waist or EU). */
export function isBottomSize(value: string): boolean {
  const n = numberOf(value);
  return letterIndex(value) >= 0 || (n !== null && n >= 24 && n <= 60 && Number.isInteger(n));
}

/** Shoe size: EU 33–50, halves allowed (38,5 / 38.5). */
export function isShoeSize(value: string): boolean {
  const n = numberOf(value);
  return n !== null && n >= 33 && n <= 50 && Number.isInteger(n * 2);
}

/** The stored spelling: letters upper case, "38,5" → "38.5", "" = cleared. */
export function normalizeSize(value: string): string {
  const v = value.trim();
  const n = numberOf(v);
  return n !== null && !/^[A-Z]/i.test(v) ? String(n) : v.toUpperCase();
}

/** "S · 38 · 38,5" for the Profil row (Turkish decimal comma is the app's spelling of a half size). */
export function sizesLine(profile: BodyProfile): string {
  return [profile.size, profile.bottomSize, profile.shoeSize?.replace('.', ',')].filter(Boolean).join(' · ');
}
