import {
  BEAUTY_TIP_KINDS,
  BEAUTY_TIP_REASONS,
  BEAUTY_TYPES,
  subtypesOf,
  type BeautyField,
  type BeautyFields,
  type BeautyItem,
  type BeautySubtype,
  type BeautyTip,
  type BeautyTipKind,
  type BeautyTipReason,
  type BeautyTips,
  type BeautyType,
} from '@/api/contracts/beauty';

import type { ProductWire } from './catalog';
import { toProductSummary } from './store';

/** GET / POST / PUT v1/tenant/beauty — camelCase enums. */
export type BeautyItemWire = {
  id: string;
  status: 'recognizing' | 'ready' | 'failed';
  saved: boolean;
  brand: string | null;
  name: string | null;
  type: string | null;
  subtype: string | null;
  shadeName: string | null;
  shadeHex: string | null;
  amount: string | null;
  imageUrl: string | null;
  flaggedFields: string[];
  failure: string | null;
  jobId: string | null;
  version: number;
  createdAt: string;
  updatedAt: string;
  /** Güzellik 2. faz; older servers omit them. */
  openedOn?: string | null;
  lifetimeMonths?: number | null;
  defaultLifetimeMonths?: number;
  expiresOn?: string | null;
  remindOn?: string | null;
  refill?: ProductWire | null;
};

/** `openedOn: ""` clears the opening day, `lifetimeMonths: 0` goes back to the default. */
export type SaveBeautyWire = Omit<BeautyFields, 'openedOn' | 'lifetimeMonths'> & { openedOn: string; lifetimeMonths: number; baseVersion?: number };

const FIELDS: readonly BeautyField[] = ['brand', 'name', 'type', 'shade', 'amount'];

export function toBeautyItem(wire: BeautyItemWire): BeautyItem {
  const type = (BEAUTY_TYPES as readonly string[]).includes(wire.type ?? '') ? (wire.type as BeautyType) : null;
  const subtype = (subtypesOf(type) as readonly string[]).includes(wire.subtype ?? '') ? (wire.subtype as BeautySubtype) : null;
  return {
    id: wire.id,
    status: wire.status,
    saved: wire.saved,
    brand: wire.brand,
    name: wire.name,
    type,
    subtype,
    shadeName: wire.shadeName,
    shadeHex: wire.shadeHex,
    amount: wire.amount,
    imageUrl: wire.imageUrl,
    flaggedFields: wire.flaggedFields.filter((f): f is BeautyField => (FIELDS as readonly string[]).includes(f)),
    failure: wire.failure,
    version: wire.version,
    createdAt: wire.createdAt,
    openedOn: wire.openedOn ?? null,
    lifetimeMonths: wire.lifetimeMonths ?? null,
    defaultLifetimeMonths: wire.defaultLifetimeMonths ?? 12,
    expiresOn: wire.expiresOn ?? null,
    remindOn: wire.remindOn ?? null,
    ...(wire.refill !== undefined ? { refill: wire.refill ? toProductSummary(wire.refill) : null } : {}),
  };
}

export function fromBeautyFields(fields: BeautyFields, baseVersion?: number): SaveBeautyWire {
  return { ...fields, openedOn: fields.openedOn ?? '', lifetimeMonths: fields.lifetimeMonths ?? 0, ...(baseVersion ? { baseVersion } : {}) };
}

export type BeautyTipWire = {
  kind: string;
  source: string;
  reason: string;
  lookColorId: string | null;
  lookColorName?: string | null;
  shadeColorId: string | null;
  item: BeautyItemWire | null;
  product: ProductWire | null;
};
export type BeautyTipsWire = { lookId: string; occasion: string | null; season: string; tips: BeautyTipWire[] };

/** Unknown kinds or reasons (a newer server) and tips without their product are dropped. */
export function toBeautyTips(wire: BeautyTipsWire): BeautyTips {
  const tips: BeautyTip[] = [];
  for (const t of wire.tips) {
    if (!(BEAUTY_TIP_KINDS as readonly string[]).includes(t.kind) || !(BEAUTY_TIP_REASONS as readonly string[]).includes(t.reason)) continue;
    const source = t.source === 'bag' ? 'bag' : 'catalog';
    const item = t.item ? toBeautyItem(t.item) : null;
    const product = t.product ? toProductSummary(t.product) : null;
    if ((source === 'bag' && !item) || (source === 'catalog' && !product)) continue;
    tips.push({ kind: t.kind as BeautyTipKind, source, reason: t.reason as BeautyTipReason, lookColorId: t.lookColorId, lookColorName: t.lookColorName ?? null, shadeColorId: t.shadeColorId, item, product });
  }
  return { lookId: wire.lookId, occasion: wire.occasion, season: wire.season, tips };
}
