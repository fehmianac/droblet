import type { ProductSummary } from './store';

/**
 * Güzellik çantası (request 2026-12-23 §4, canvas 10g / 12g / 11g): the user's beauty products, apart from the wardrobe —
 * never a piece of an outfit, look or trip.
 */
export const BEAUTY_TYPES = ['makeup', 'skincare', 'fragrance', 'haircare', 'bodycare'] as const;
export type BeautyType = (typeof BEAUTY_TYPES)[number];

/** Makeup sub-types (server BeautyCatalog); the other types have none. */
export const MAKEUP_SUBTYPES = [
  'lipstick',
  'lip-gloss',
  'nail-polish',
  'foundation',
  'concealer',
  'powder',
  'blush',
  'bronzer',
  'highlighter',
  'eyeshadow',
  'eyeliner',
  'mascara',
  'brow',
  'other',
] as const;
export type MakeupSubtype = (typeof MAKEUP_SUBTYPES)[number];

/** Fragrance sub-types (Güzellik 2. faz): the light ones suit the day, the rich ones the evening. */
export const FRAGRANCE_SUBTYPES = ['edt', 'edp', 'parfum', 'cologne', 'body-mist'] as const;
export type FragranceSubtype = (typeof FRAGRANCE_SUBTYPES)[number];
export type BeautySubtype = MakeupSubtype | FragranceSubtype;

export function subtypesOf(type: BeautyType | null): readonly BeautySubtype[] {
  if (type === 'makeup') return MAKEUP_SUBTYPES;
  if (type === 'fragrance') return FRAGRANCE_SUBTYPES;
  return [];
}

/** How long a product lasts once opened (canvas 12g+): the chips, and the server's limits. */
export const LIFETIME_CHOICES = [3, 6, 12, 24, 36] as const;
export const LIFETIME_LIMITS = { min: 1, max: 60 } as const;

export type BeautyStatus = 'recognizing' | 'ready' | 'failed';
/** Fields the recognition was unsure of: the form marks them. */
export type BeautyField = 'brand' | 'name' | 'type' | 'shade' | 'amount';

export const BEAUTY_LIMITS = { brand: 60, name: 80, shadeName: 40, amount: 20 } as const;

export type BeautyFields = {
  brand: string | null;
  name: string | null;
  type: BeautyType | null;
  subtype: BeautySubtype | null;
  shadeName: string | null;
  /** #RRGGBB, makeup only. */
  shadeHex: string | null;
  /** As printed: "50 ml", "3,5 g". */
  amount: string | null;
  /** Güzellik 2. faz: the day it was opened (`yyyy-MM-dd`), null = not set. */
  openedOn: string | null;
  /** Months it lasts once opened; null = the type's default. */
  lifetimeMonths: number | null;
};

export type BeautyItem = BeautyFields & {
  id: string;
  status: BeautyStatus;
  /** false = a draft from a photo, not in the bag yet. */
  saved: boolean;
  imageUrl: string | null;
  flaggedFields: BeautyField[];
  /** Why recognition failed: `guardRejected` = no beauty product found. */
  failure: string | null;
  version: number;
  createdAt: string;
  /** The type's default lifetime in months (the form's note). */
  defaultLifetimeMonths: number;
  /** `yyyy-MM-dd`, set only with `openedOn`. */
  expiresOn: string | null;
  /** The day the reminder goes (or went) out; null = none pending (expired or not opened). */
  remindOn: string | null;
  /** Detail only: the catalogue sells the same product ("Mağazada aynısı var"); never for a teen. */
  refill?: ProductSummary | null;
};

export const BEAUTY_TIP_KINDS = ['lipstick', 'nailPolish', 'perfume'] as const;
export type BeautyTipKind = (typeof BEAUTY_TIP_KINDS)[number];
export const BEAUTY_TIP_REASONS = [
  'toneOnTone',
  'contrast',
  'neutralLook',
  'quietPrint',
  'softDay',
  'eveningBold',
  'season',
  'fresh',
  'rich',
  'signature',
] as const;
export type BeautyTipReason = (typeof BEAUTY_TIP_REASONS)[number];

/** One line of "Bu kombinle şunu dene" (canvas 14g): from the bag (`item`) or the store (`product`). */
export type BeautyTip = {
  kind: BeautyTipKind;
  source: 'bag' | 'catalog';
  reason: BeautyTipReason;
  /** The look's colour the shade answers (palette id), when the reason is about colour. */
  lookColorId: string | null;
  /** That colour's name in the user's language (server). */
  lookColorName: string | null;
  shadeColorId: string | null;
  item: BeautyItem | null;
  product: ProductSummary | null;
};

/** `GET v1/tenant/look/{id}/beauty-tips` — rule based, no AI. */
export type BeautyTips = { lookId: string; occasion: string | null; season: string; tips: BeautyTip[] };
