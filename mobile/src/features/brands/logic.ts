import type { Brand } from '@/api/contracts/store';

/** Markalarım search: case- and accent-tolerant contains on the brand name (Turkish dotted/dotless i included). */
export function matchesBrand(brand: Brand, query: string): boolean {
  const fold = (s: string) =>
    s
      .toLocaleLowerCase('tr')
      .normalize('NFD')
      .replace(/[̀-ͯ]/g, '')
      .replace(/ı/g, 'i');
  const q = fold(query.trim());
  return q.length === 0 || fold(brand.name).includes(q);
}

/** Followed brands in the order they were followed; ids the list no longer has (retired, other segment) drop out. */
export function followedBrands(brands: Brand[], followedIds: string[]): Brand[] {
  const byId = new Map(brands.map((b) => [b.id, b]));
  return followedIds.map((id) => byId.get(id)).filter((b): b is Brand => b !== undefined);
}
