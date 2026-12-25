/**
 * Çocuk dolabı (request 2026-12-23 §1 and §10, docs/api/kids.md, canvas page "Çocuk dolabı"). The wire is camelCase and
 * the app uses it as is. Nothing on the child side carries a price: only the parent's wish list (`ParentWish`) has one.
 */
export const KID_CATEGORIES = ['clothing', 'shoes', 'plush', 'figure', 'bag', 'hairAccessory', 'cosmetics'] as const;
export type KidCategory = (typeof KID_CATEGORIES)[number];

/** The closet's chips (canvas CocukDolap): clothing and shoes share one chip, "Kıyafet ve ayakkabı". */
export const KID_FILTERS = ['all', 'wear', 'plush', 'figure', 'bag', 'hairAccessory', 'cosmetics'] as const;
export type KidFilter = (typeof KID_FILTERS)[number];

export const KID_OCCASIONS = ['daily', 'school', 'special'] as const;
export type KidOccasion = (typeof KID_OCCASIONS)[number];

export const KID_SUBTYPES: Partial<Record<KidCategory, readonly string[]>> = {
  clothing: ['top', 'bottom', 'dress', 'outerwear'],
  bag: ['backpack', 'shoulder-bag', 'bag-charm'],
  hairAccessory: ['clip', 'tiara', 'headband'],
};

export const KID_AVATARS = ['bear', 'bunny', 'fox', 'whale', 'star', 'cloud'] as const;
export type KidAvatar = (typeof KID_AVATARS)[number];

/** Pieces a parent may show to approved friends: the collection, bags and hair accessories (never clothing or cosmetics). */
export const isShareable = (category: KidCategory | null) => category === 'plush' || category === 'figure' || category === 'bag' || category === 'hairAccessory';
export const takesOccasion = (category: KidCategory | null) => category === 'clothing' || category === 'shoes';
export const takesSeries = (category: KidCategory | null) => category === 'plush' || category === 'figure';

export const KID_LIMITS = { name: 120, brand: 80, series: 80, childName: 40 } as const;

export type ChildCounts = { items: number; collection: number; openWishes: number; friends: number };

export type ChildProfile = {
  id: string;
  name: string;
  birthYear: number;
  age: number;
  avatar: KidAvatar;
  sharingEnabled: boolean;
  counts: ChildCounts;
  version: number;
  createdAt: string;
};

export type KidsState = {
  enabled: boolean;
  recognitionEnabled: boolean;
  hasPin: boolean;
  minAge: number;
  maxAge: number;
  consentTextVersion: string;
  maxProfiles: number;
  profiles: ChildProfile[];
};

export type NewChild = { name: string; birthYear: number; avatar: KidAvatar; pin: string | null; confirmParent: boolean; consentTextVersion: string };

export type KidItemField = 'category' | 'name' | 'brand' | 'series' | 'ageMin';

export type KidItem = {
  id: string;
  childId: string;
  status: 'recognizing' | 'ready' | 'failed';
  saved: boolean;
  category: KidCategory | null;
  subtype: string | null;
  occasions: KidOccasion[];
  name: string | null;
  brand: string | null;
  series: string | null;
  colors: string[];
  ageMin: number | null;
  catalogProductId: string | null;
  imageUrl: string | null;
  shared: boolean;
  hearts: number;
  flaggedFields: string[];
  /** `personInPhoto` = a person was seen: the photo was deleted at once. */
  failure: string | null;
  jobId: string | null;
  version: number;
  createdAt: string;
  updatedAt: string;
};

export type KidItemFields = {
  category: KidCategory | null;
  subtype: string | null;
  occasions: KidOccasion[];
  name: string | null;
  brand: string | null;
  series: string | null;
  ageMin: number | null;
  shared: boolean;
};

/** A catalog product as a child sees it: no price, no link. */
export type KidProduct = {
  id: string;
  brandId: string;
  brandName: string;
  name: string;
  category: KidCategory;
  series: string | null;
  ageMin: number | null;
  images: string[];
  owned: boolean;
  wished: boolean;
};

export type KidCatalogPage = { items: KidProduct[]; pageToken: string | null; total: number };

export type KidMissingPiece = { productId: string; name: string; imageUrl: string | null; wished: boolean };

export type KidShelf = {
  id: string;
  brand: string | null;
  series: string | null;
  category: KidCategory;
  owned: KidItem[];
  missing: KidMissingPiece[];
  ownedCount: number;
  totalCount: number;
};

export type KidOutfit = { occasion: KidOccasion; pieces: KidItem[]; missingSlots: string[]; seed: number };

export type KidWishStatus = 'open' | 'bought';

export type KidWish = { productId: string; status: KidWishStatus; product: KidProduct | null; createdAt: string };

/** The parent's view: the catalog product with its price (`priceMinor`, kuruş). */
export type ParentWish = {
  childId: string;
  childName: string;
  productId: string;
  status: KidWishStatus;
  product: { id: string; name: string; brandName?: string | null; priceMinor: number; currency?: string; affiliateUrl?: string | null; images?: string[]; series?: string | null } | null;
  createdAt: string;
};

export type KidFriend = { friendshipId: string; name: string; avatar: KidAvatar; since: string };

export type FriendCode = { code: string; expiresAt: string };

export type KidSharedItem = {
  id: string;
  category: KidCategory | null;
  subtype: string | null;
  name: string | null;
  brand: string | null;
  series: string | null;
  imageUrl: string | null;
  hearts: number;
  heartedByMe: boolean;
};

export type KidFriendShelf = { friend: KidFriend; sharingEnabled: boolean; items: KidSharedItem[] };

export type PinAnswer = { ok: true } | { ok: false; locked: boolean; attemptsLeft: number; lockedUntil: string | null };
