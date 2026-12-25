import type { BeautyFields, BeautyItem, BeautyTips } from '@/api/contracts/beauty';
import { ONE_SIZE, type ProductCategory } from '@/api/contracts/store';
import { ApiError } from '@/api/errors';
import { defaultLifetimeMonths, expiresOn, remindOn } from '@/features/beauty/lifetime';
import { toIsoDate } from '@/lib/format';

/** Güzellik çantası fixtures (tests / showcase): an in-memory bag the hooks read and write. */
const seed = (): BeautyItem[] => [
  item('bty_001', { brand: 'MAC', name: 'Matte Lipstick', type: 'makeup', subtype: 'lipstick', shadeName: 'Velvet Teddy', shadeHex: '#A8625A', amount: '3 g', openedOn: '2026-01-02', lifetimeMonths: null }),
  item('bty_002', { brand: 'Jo Malone', name: 'Wood Sage & Sea Salt', type: 'fragrance', subtype: null, shadeName: null, shadeHex: null, amount: '100 ml', openedOn: null, lifetimeMonths: null }),
  item('bty_003', { brand: 'La Roche-Posay', name: 'Nemlendirici', type: 'skincare', subtype: null, shadeName: null, shadeHex: null, amount: '50 ml', openedOn: null, lifetimeMonths: null }),
];

/** The lifetime fields the server derives (Güzellik 2. faz). */
function derived(fields: BeautyFields) {
  const months = fields.lifetimeMonths ?? defaultLifetimeMonths(fields.type, fields.subtype);
  return {
    defaultLifetimeMonths: defaultLifetimeMonths(fields.type, fields.subtype),
    expiresOn: expiresOn(fields.openedOn, months),
    remindOn: remindOn(fields.openedOn, months, toIsoDate(new Date())),
  };
}

function item(id: string, fields: BeautyFields, extra: Partial<BeautyItem> = {}): BeautyItem {
  return { id, status: 'ready', saved: true, imageUrl: null, flaggedFields: [], failure: null, version: 2, createdAt: '2026-12-20T10:00:00Z', ...fields, ...derived(fields), ...extra };
}

let bag: BeautyItem[] = seed();

export function resetBeautyFixtures(items?: BeautyItem[]): void {
  bag = items ?? seed();
}

export const beautyFixtureItem = item;

export function fixtureBeautyList(): BeautyItem[] {
  return bag.filter((b) => b.saved).map((b) => ({ ...b }));
}

/** The store's product the tips and the refill point at (a nail polish; the lipstick's "same product" below). */
const essie = {
  id: 'prd_essie_ballet',
  brandId: 'brd_essie',
  brandName: 'Essie',
  name: 'Ballet Slippers',
  price: { amountMinor: 28_900, currency: 'TRY' },
  imageUrl: null,
  // The app has no beauty shelf of its own yet; the wire passes the server's `makeup` through.
  category: 'makeup' as ProductCategory,
  colors: ['blush'],
  sizes: [ONE_SIZE],
};

/** The detail (GET by id) carries the refill: the store sells the MAC lipstick too. */
export function fixtureBeautyGet(id: string): BeautyItem {
  const found = bag.find((b) => b.id === id);
  if (!found) throw new ApiError('http', 404, null);
  const sameInStore = found.brand === 'MAC' && found.subtype === 'lipstick';
  return { ...found, refill: sameInStore ? { ...essie, id: 'prd_mac_matte', brandId: 'brd_mac', brandName: 'MAC', name: 'Matte Lipstick', price: { amountMinor: 89_990, currency: 'TRY' } } : null };
}

/** A photo was uploaded: the fixture "recognises" it at once (ready with a flagged shade). */
export function fixtureBeautyStart(uploadId: string, manual: boolean): BeautyItem {
  const draft = manual
    ? item(uploadId, { brand: null, name: null, type: null, subtype: null, shadeName: null, shadeHex: null, amount: null, openedOn: null, lifetimeMonths: null }, { saved: false, version: 1 })
    : item(uploadId, { brand: 'MAC', name: 'Matte Lipstick', type: 'makeup', subtype: 'lipstick', shadeName: 'Velvet Teddy', shadeHex: '#A8625A', amount: null, openedOn: null, lifetimeMonths: null }, { saved: false, version: 2, flaggedFields: ['shade'] });
  bag = [draft, ...bag.filter((b) => b.id !== uploadId)];
  return { ...draft };
}

export function fixtureBeautySave(id: string, fields: BeautyFields): BeautyItem {
  const existing = bag.find((b) => b.id === id);
  const saved = existing
    ? { ...existing, ...fields, ...derived(fields), saved: true, flaggedFields: [], version: existing.version + 1 }
    : item(id, fields, { version: 1, createdAt: new Date().toISOString() });
  bag = [saved, ...bag.filter((b) => b.id !== id)];
  return { ...saved };
}

export function fixtureBeautyDelete(id: string): void {
  bag = bag.filter((b) => b.id !== id);
}

/** "Bu kombinle şunu dene" (canvas 14g): the bag's lipstick and perfume, a nail polish from the store. */
export function fixtureBeautyTips(lookId: string): BeautyTips {
  const lipstick = bag.find((b) => b.saved && b.subtype === 'lipstick') ?? null;
  const perfume = bag.find((b) => b.saved && b.type === 'fragrance') ?? null;
  return {
    lookId,
    occasion: 'office',
    season: 'winter',
    tips: [
      ...(lipstick ? [{ kind: 'lipstick' as const, source: 'bag' as const, reason: 'contrast' as const, lookColorId: 'navy', lookColorName: 'Lacivert', shadeColorId: 'terracotta', item: { ...lipstick }, product: null }] : []),
      {
        kind: 'nailPolish',
        source: 'catalog',
        reason: 'softDay',
        lookColorId: null,
        lookColorName: null,
        shadeColorId: 'blush',
        item: null,
        product: { ...essie },
      },
      ...(perfume ? [{ kind: 'perfume' as const, source: 'bag' as const, reason: 'fresh' as const, lookColorId: null, lookColorName: null, shadeColorId: null, item: { ...perfume }, product: null }] : []),
    ],
  };
}
