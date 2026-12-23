import type { BeautyFields, BeautyItem } from '@/api/contracts/beauty';
import { ApiError } from '@/api/errors';

/** Güzellik çantası fixtures (tests / showcase): an in-memory bag the hooks read and write. */
const seed = (): BeautyItem[] => [
  item('bty_001', { brand: 'MAC', name: 'Matte Lipstick', type: 'makeup', subtype: 'lipstick', shadeName: 'Velvet Teddy', shadeHex: '#A8625A', amount: '3 g' }),
  item('bty_002', { brand: 'Jo Malone', name: 'Wood Sage & Sea Salt', type: 'fragrance', subtype: null, shadeName: null, shadeHex: null, amount: '100 ml' }),
  item('bty_003', { brand: 'La Roche-Posay', name: 'Nemlendirici', type: 'skincare', subtype: null, shadeName: null, shadeHex: null, amount: '50 ml' }),
];

function item(id: string, fields: BeautyFields, extra: Partial<BeautyItem> = {}): BeautyItem {
  return { id, status: 'ready', saved: true, imageUrl: null, flaggedFields: [], failure: null, version: 2, createdAt: '2026-12-20T10:00:00Z', ...fields, ...extra };
}

let bag: BeautyItem[] = seed();

export function resetBeautyFixtures(items?: BeautyItem[]): void {
  bag = items ?? seed();
}

export const beautyFixtureItem = item;

export function fixtureBeautyList(): BeautyItem[] {
  return bag.filter((b) => b.saved).map((b) => ({ ...b }));
}

export function fixtureBeautyGet(id: string): BeautyItem {
  const found = bag.find((b) => b.id === id);
  if (!found) throw new ApiError('http', 404, null);
  return { ...found };
}

/** A photo was uploaded: the fixture "recognises" it at once (ready with a flagged shade). */
export function fixtureBeautyStart(uploadId: string, manual: boolean): BeautyItem {
  const draft = manual
    ? item(uploadId, { brand: null, name: null, type: null, subtype: null, shadeName: null, shadeHex: null, amount: null }, { saved: false, version: 1 })
    : item(uploadId, { brand: 'MAC', name: 'Matte Lipstick', type: 'makeup', subtype: 'lipstick', shadeName: 'Velvet Teddy', shadeHex: '#A8625A', amount: null }, { saved: false, version: 2, flaggedFields: ['shade'] });
  bag = [draft, ...bag.filter((b) => b.id !== uploadId)];
  return { ...draft };
}

export function fixtureBeautySave(id: string, fields: BeautyFields): BeautyItem {
  const existing = bag.find((b) => b.id === id);
  const saved = existing
    ? { ...existing, ...fields, saved: true, flaggedFields: [], version: existing.version + 1 }
    : item(id, fields, { version: 1, createdAt: new Date().toISOString() });
  bag = [saved, ...bag.filter((b) => b.id !== id)];
  return { ...saved };
}

export function fixtureBeautyDelete(id: string): void {
  bag = bag.filter((b) => b.id !== id);
}
