import { BEAUTY_TYPES, MAKEUP_SUBTYPES, type BeautyField, type BeautyFields, type BeautyItem, type BeautyType, type MakeupSubtype } from '@/api/contracts/beauty';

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
};

export type SaveBeautyWire = BeautyFields & { baseVersion?: number };

const FIELDS: readonly BeautyField[] = ['brand', 'name', 'type', 'shade', 'amount'];

export function toBeautyItem(wire: BeautyItemWire): BeautyItem {
  const type = (BEAUTY_TYPES as readonly string[]).includes(wire.type ?? '') ? (wire.type as BeautyType) : null;
  const subtype = (MAKEUP_SUBTYPES as readonly string[]).includes(wire.subtype ?? '') ? (wire.subtype as MakeupSubtype) : null;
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
  };
}
