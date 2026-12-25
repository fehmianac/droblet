import { fromBeautyFields, toBeautyItem, toBeautyTips, type BeautyItemWire } from '@/api/wire/beauty';
import { toNotification } from '@/api/wire/notifications';

import { daysUntil, defaultLifetimeMonths, expiresOn, remindOn, usedShare } from './lifetime';

const wire = (extra: Partial<BeautyItemWire> = {}): BeautyItemWire => ({
  id: 'b1',
  status: 'ready',
  saved: true,
  brand: 'Jo Malone',
  name: 'Wood Sage',
  type: 'fragrance',
  subtype: 'cologne',
  shadeName: null,
  shadeHex: null,
  amount: '100 ml',
  imageUrl: null,
  flaggedFields: [],
  failure: null,
  jobId: null,
  version: 2,
  createdAt: '2026-12-20T10:00:00Z',
  updatedAt: '2026-12-20T10:00:00Z',
  ...extra,
});

const product = {
  id: 'p1', brandId: 'b', brandName: 'Essie', name: 'Ballet Slippers', description: null, category: 'shirt' as const, slot: 'top' as const, colors: ['blush'], sizes: [],
  priceMinor: 28_900, previousPriceMinor: null, currency: 'TRY', priceBand: 'highStreet' as const, images: [], available: true, createdAt: '2026-12-01T00:00:00Z',
};

describe('Güzellik 2. faz wire', () => {
  it('reads the shelf life, a fragrance sub-type and the refill; an older server reads as no opening day', () => {
    const item = toBeautyItem(wire({ openedOn: '2026-12-01', lifetimeMonths: 12, defaultLifetimeMonths: 36, expiresOn: '2027-12-01', remindOn: '2027-11-17', refill: null }));
    expect(item).toMatchObject({ subtype: 'cologne', openedOn: '2026-12-01', lifetimeMonths: 12, defaultLifetimeMonths: 36, expiresOn: '2027-12-01', remindOn: '2027-11-17', refill: null });
    const old = toBeautyItem(wire({ subtype: 'lipstick' }));
    expect(old).toMatchObject({ subtype: null, openedOn: null, lifetimeMonths: null, defaultLifetimeMonths: 12, expiresOn: null });
    expect('refill' in old).toBe(false);
  });

  it('sends "" and 0 to clear the opening day and go back to the default', () => {
    const fields = { brand: 'X', name: null, type: 'skincare' as const, subtype: null, shadeName: null, shadeHex: null, amount: null, openedOn: null, lifetimeMonths: null };
    expect(fromBeautyFields(fields)).toMatchObject({ openedOn: '', lifetimeMonths: 0 });
    expect(fromBeautyFields({ ...fields, openedOn: '2026-12-25', lifetimeMonths: 6 }, 3)).toMatchObject({ openedOn: '2026-12-25', lifetimeMonths: 6, baseVersion: 3 });
  });

  it('keeps the tips it can phrase and drops the rest', () => {
    const tips = toBeautyTips({
      lookId: 'l1',
      occasion: 'office',
      season: 'winter',
      tips: [
        { kind: 'lipstick', source: 'bag', reason: 'contrast', lookColorId: 'navy', lookColorName: 'Lacivert', shadeColorId: 'terracotta', item: wire({ type: 'makeup', subtype: 'lipstick' }), product: null },
        { kind: 'nailPolish', source: 'catalog', reason: 'softDay', lookColorId: null, shadeColorId: 'blush', item: null, product },
        { kind: 'eyeliner', source: 'bag', reason: 'contrast', lookColorId: null, shadeColorId: null, item: wire(), product: null },
        { kind: 'perfume', source: 'catalog', reason: 'fresh', lookColorId: null, shadeColorId: null, item: null, product: null },
      ],
    });
    expect(tips.tips.map((t) => [t.kind, t.source, t.lookColorName])).toEqual([
      ['lipstick', 'bag', 'Lacivert'],
      ['nailPolish', 'catalog', null],
    ]);
    expect(tips.tips[1].product?.price).toEqual({ amountMinor: 28_900, currency: 'TRY' });
  });

  it('the refill reminder keeps its item and day in the inbox', () => {
    expect(toNotification({ id: 'n', type: 'beauty_refill', createdAt: '2026-12-25T16:00:00Z', readAt: null, data: { itemId: 'b1', expiresOn: '2027-01-02', productId: 'p1' } })?.data).toEqual({
      itemId: 'b1',
      expiresOn: '2027-01-02',
      productId: 'p1',
    });
    expect(toNotification({ id: 'n', type: 'beauty_refill', createdAt: '2026-12-25T16:00:00Z', readAt: null, data: { expiresOn: 'soon' } })?.data).toEqual({});
  });
});

describe('Güzellik 2. faz shelf life (mirrors the server)', () => {
  it('defaults by type and sub-type', () => {
    expect(defaultLifetimeMonths('makeup', 'mascara')).toBe(3);
    expect(defaultLifetimeMonths('makeup', 'eyeliner')).toBe(6);
    expect(defaultLifetimeMonths('makeup', 'powder')).toBe(24);
    expect(defaultLifetimeMonths('makeup', 'lipstick')).toBe(12);
    expect(defaultLifetimeMonths('skincare', null)).toBe(6);
    expect(defaultLifetimeMonths('fragrance', 'edp')).toBe(36);
    expect(defaultLifetimeMonths(null, null)).toBe(12);
  });

  it('counts the end, the reminder (a week ahead for short lives, two weeks else, never before today) and the bar', () => {
    expect(expiresOn('2026-01-31', 1)).toBe('2026-02-28');
    expect(remindOn('2026-01-02', 12, '2026-12-01')).toBe('2026-12-19');
    expect(remindOn('2026-10-01', 3, '2026-12-01')).toBe('2026-12-25');
    expect(remindOn('2026-01-02', 12, '2026-12-25')).toBe('2026-12-25');
    expect(remindOn('2025-01-02', 12, '2026-12-25')).toBeNull();
    expect(daysUntil('2027-01-02', '2026-12-25')).toBe(8);
    expect(usedShare('2026-01-01', '2027-01-01', '2026-07-02')).toBeCloseTo(0.5, 1);
    expect(usedShare('2026-01-01', '2027-01-01', '2028-01-01')).toBe(1);
  });
});
