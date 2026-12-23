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

export type BeautyStatus = 'recognizing' | 'ready' | 'failed';
/** Fields the recognition was unsure of: the form marks them. */
export type BeautyField = 'brand' | 'name' | 'type' | 'shade' | 'amount';

export const BEAUTY_LIMITS = { brand: 60, name: 80, shadeName: 40, amount: 20 } as const;

export type BeautyFields = {
  brand: string | null;
  name: string | null;
  type: BeautyType | null;
  subtype: MakeupSubtype | null;
  shadeName: string | null;
  /** #RRGGBB, makeup only. */
  shadeHex: string | null;
  /** As printed: "50 ml", "3,5 g". */
  amount: string | null;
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
};
