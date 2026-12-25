import type {
  ChildProfile,
  FriendCode,
  KidCatalogPage,
  KidCategory,
  KidFriend,
  KidFriendShelf,
  KidItem,
  KidItemFields,
  KidOccasion,
  KidOutfit,
  KidProduct,
  KidShelf,
  KidsState,
  KidWish,
  NewChild,
  ParentWish,
  PinAnswer,
} from '@/api/contracts/kids';
import { ApiError } from '@/api/errors';

/** Çocuk dolabı fixtures (tests / showcase): an in-memory family the hooks read and write. PIN = 1234. */
const NOW = '2026-12-20T10:00:00Z';
const PIN = '1234';

function item(id: string, childId: string, fields: Partial<KidItem>): KidItem {
  return {
    id, childId, status: 'ready', saved: true, category: null, subtype: null, occasions: [], name: null, brand: null, series: null, colors: [],
    ageMin: null, catalogProductId: null, imageUrl: null, shared: false, hearts: 0, flaggedFields: [], failure: null, jobId: null, version: 1,
    createdAt: NOW, updatedAt: NOW, ...fields,
  };
}

function product(id: string, brandName: string, name: string, category: KidCategory, series: string | null, priceMinor: number): KidProduct & { priceMinor: number } {
  return { id, brandId: brandName.toLowerCase().replace(/\s/g, ''), brandName, name, category, series, ageMin: null, images: [], owned: false, wished: false, priceMinor };
}

type World = {
  hasPin: boolean;
  wrong: number;
  profiles: ChildProfile[];
  items: KidItem[];
  wishes: { childId: string; productId: string; status: 'open' | 'bought'; createdAt: string }[];
  friends: (KidFriend & { childId: string; shelf: KidFriendShelf['items']; sharing: boolean })[];
  catalog: (KidProduct & { priceMinor: number })[];
};

const seed = (): World => ({
  hasPin: true,
  wrong: 0,
  profiles: [
    { id: 'kid_defne', name: 'Defne', birthYear: 2019, age: 7, avatar: 'bear', sharingEnabled: true, counts: { items: 0, collection: 0, openWishes: 0, friends: 0 }, version: 1, createdAt: NOW },
    { id: 'kid_can', name: 'Can', birthYear: 2016, age: 10, avatar: 'fox', sharingEnabled: false, counts: { items: 0, collection: 0, openWishes: 0, friends: 0 }, version: 1, createdAt: NOW },
  ],
  items: [
    item('ki_bear', 'kid_defne', { category: 'plush', name: 'Bartholomew ayı', brand: 'Jellycat', shared: true, hearts: 3 }),
    item('ki_labubu', 'kid_defne', { category: 'figure', name: 'Labubu figürü', brand: 'Pop Mart', series: 'The Monsters', shared: true, hearts: 5, catalogProductId: 'kp_labubu' }),
    item('ki_hoodie', 'kid_defne', { category: 'clothing', subtype: 'top', name: 'Pembe kapüşonlu', brand: 'LC Waikiki', occasions: ['daily'] }),
    item('ki_polo', 'kid_defne', { category: 'clothing', subtype: 'top', name: 'Beyaz polo yaka', occasions: ['school'] }),
    item('ki_skirt', 'kid_defne', { category: 'clothing', subtype: 'bottom', name: 'Pileli etek', occasions: ['school'] }),
    item('ki_shoes', 'kid_defne', { category: 'shoes', name: 'Okul ayakkabısı', occasions: ['school'] }),
    item('ki_backpack', 'kid_defne', { category: 'bag', subtype: 'backpack', name: 'Sırt çantası', shared: true }),
    item('ki_bow', 'kid_defne', { category: 'hairAccessory', subtype: 'clip', name: 'Kadife kurdele toka', shared: true, hearts: 2 }),
  ],
  wishes: [{ childId: 'kid_defne', productId: 'kp_avocado', status: 'bought', createdAt: NOW }],
  friends: [
    {
      friendshipId: 'fr_ela', childId: 'kid_defne', name: 'Ela', avatar: 'bunny', since: NOW, sharing: true,
      shelf: [
        { id: 'el_bunny', category: 'plush', subtype: null, name: 'Bashful tavşan', brand: 'Jellycat', series: null, imageUrl: null, hearts: 2, heartedByMe: true },
        { id: 'el_bear', category: 'plush', subtype: null, name: 'Bartholomew ayı', brand: 'Jellycat', series: null, imageUrl: null, hearts: 0, heartedByMe: false },
      ],
    },
  ],
  catalog: [
    product('kp_labubu', 'Pop Mart', 'Labubu', 'figure', 'The Monsters', 115_000),
    product('kp_zimomo', 'Pop Mart', 'Zimomo', 'figure', 'The Monsters', 115_000),
    product('kp_tycoco', 'Pop Mart', 'Tycoco', 'figure', 'The Monsters', 115_000),
    product('kp_bunny', 'Jellycat', 'Bashful tavşan', 'plush', null, 89_900),
    product('kp_avocado', 'Jellycat', 'Avokado peluş', 'plush', 'Amuseables', 89_900),
  ],
});

let world: World = seed();

export function resetKidsFixtures(next?: Partial<World>): void {
  world = { ...seed(), ...next };
}

const notFound = () => new ApiError('http', 404, { status: 404, code: 'child_not_found' });

function counted(p: ChildProfile): ChildProfile {
  const items = world.items.filter((i) => i.childId === p.id && i.saved);
  return {
    ...p,
    counts: {
      items: items.length,
      collection: items.filter((i) => i.category === 'plush' || i.category === 'figure').length,
      openWishes: world.wishes.filter((w) => w.childId === p.id && w.status === 'open').length,
      friends: world.friends.filter((f) => f.childId === p.id).length,
    },
  };
}

function childProduct(p: KidProduct, childId: string): KidProduct {
  const { id, brandId, brandName, name, category, series, ageMin, images } = p;
  return {
    id, brandId, brandName, name, category, series, ageMin, images,
    owned: world.items.some((i) => i.childId === childId && i.catalogProductId === id),
    wished: world.wishes.some((w) => w.childId === childId && w.productId === id),
  };
}

export const kidsFixtures = {
  state: (): KidsState => ({
    enabled: true, recognitionEnabled: true, hasPin: world.hasPin, minAge: 3, maxAge: 12, consentTextVersion: '2026-12-25-taslak', maxProfiles: 5,
    profiles: world.profiles.map(counted),
  }),
  create(input: NewChild): ChildProfile {
    if (!world.hasPin && !input.pin) throw new ApiError('http', 422, { status: 422, code: 'pin_required' });
    const profile: ChildProfile = {
      id: `kid_${world.profiles.length + 1}`, name: input.name, birthYear: input.birthYear, age: new Date().getFullYear() - input.birthYear, avatar: input.avatar,
      sharingEnabled: false, counts: { items: 0, collection: 0, openWishes: 0, friends: 0 }, version: 1, createdAt: NOW,
    };
    world.hasPin = true;
    world.profiles = [...world.profiles, profile];
    return profile;
  },
  update(childId: string, patch: { sharingEnabled?: boolean }): ChildProfile {
    const p = world.profiles.find((x) => x.id === childId);
    if (!p) throw notFound();
    const next = { ...p, ...patch, version: p.version + 1 };
    world.profiles = world.profiles.map((x) => (x.id === childId ? next : x));
    return counted(next);
  },
  remove(childId: string) {
    world.profiles = world.profiles.filter((x) => x.id !== childId);
    world.items = world.items.filter((x) => x.childId !== childId);
  },
  verifyPin(pin: string): PinAnswer {
    if (world.wrong >= 5) return { ok: false, locked: true, attemptsLeft: 0, lockedUntil: NOW };
    if (pin === PIN) {
      world.wrong = 0;
      return { ok: true };
    }
    world.wrong += 1;
    return world.wrong >= 5 ? { ok: false, locked: true, attemptsLeft: 0, lockedUntil: NOW } : { ok: false, locked: false, attemptsLeft: 5 - world.wrong, lockedUntil: null };
  },
  items: (childId: string): KidItem[] => world.items.filter((i) => i.childId === childId && i.saved),
  item(childId: string, id: string): KidItem | null {
    return world.items.find((i) => i.childId === childId && i.id === id) ?? null;
  },
  start(childId: string, id: string): KidItem {
    const draft = item(id, childId, { status: 'ready', saved: false, category: 'figure', brand: 'Pop Mart', name: 'Labubu', series: 'The Monsters', flaggedFields: ['series'] });
    world.items = [...world.items, draft];
    return draft;
  },
  save(childId: string, id: string, fields: KidItemFields): KidItem {
    const existing = world.items.find((i) => i.childId === childId && i.id === id);
    const next = item(id, childId, { ...existing, ...fields, saved: true, version: (existing?.version ?? 0) + 1 });
    world.items = existing ? world.items.map((i) => (i === existing ? next : i)) : [...world.items, next];
    return next;
  },
  removeItem(childId: string, id: string) {
    world.items = world.items.filter((i) => !(i.childId === childId && i.id === id));
  },
  fromCatalog(childId: string, productId: string): KidItem {
    const p = world.catalog.find((x) => x.id === productId);
    if (!p) throw notFound();
    world.wishes = world.wishes.map((w) => (w.childId === childId && w.productId === productId ? { ...w, status: 'bought' } : w));
    return kidsFixtures.save(childId, `ki_${productId}`, {
      category: p.category, subtype: null, occasions: [], name: p.name, brand: p.brandName, series: p.series, ageMin: p.ageMin, shared: false,
    });
  },
  shelves(childId: string): KidShelf[] {
    const owned = kidsFixtures.items(childId).filter((i) => i.category === 'plush' || i.category === 'figure');
    const groups = new Map<string, KidItem[]>();
    for (const i of owned) {
      const key = `${i.brand ?? ''}#${i.series ?? ''}#${i.category}`;
      groups.set(key, [...(groups.get(key) ?? []), i]);
    }
    return [...groups.entries()].map(([key, list]) => {
      const first = list[0]!;
      const series = first.series;
      const missing = series
        ? world.catalog
            .filter((p) => p.series === series && !list.some((i) => i.catalogProductId === p.id || i.name?.toLowerCase() === p.name.toLowerCase()))
            .map((p) => ({ productId: p.id, name: p.name, imageUrl: null, wished: world.wishes.some((w) => w.childId === childId && w.productId === p.id) }))
        : [];
      return { id: key, brand: first.brand, series, category: first.category ?? 'plush', owned: list, missing, ownedCount: list.length, totalCount: list.length + missing.length };
    });
  },
  outfit(childId: string, occasion: KidOccasion, seedValue: number): KidOutfit {
    const all = kidsFixtures.items(childId);
    const fits = (i: KidItem) => i.occasions.length === 0 || i.occasions.includes(occasion);
    const pick = (list: KidItem[]) => (list.length ? list[seedValue % list.length] : undefined);
    const of = (c: KidCategory, sub?: string) => all.filter((i) => i.category === c && (!sub || i.subtype === sub) && fits(i));
    const pieces = [pick(of('clothing', 'top')), pick(of('clothing', 'bottom')), pick(of('shoes')), pick(of('bag')), pick(of('hairAccessory'))].filter((x): x is KidItem => Boolean(x));
    const missingSlots = [!of('clothing', 'top').length && 'top', !of('clothing', 'bottom').length && 'bottom', !of('shoes').length && 'shoes'].filter((x): x is string => Boolean(x));
    return { occasion, pieces, missingSlots, seed: seedValue };
  },
  catalog(childId: string, category: KidCategory | null, q: string): KidCatalogPage {
    const items = world.catalog
      .filter((p) => !category || p.category === category || (category === 'clothing' && p.category === 'shoes'))
      .filter((p) => !q || `${p.brandName} ${p.name}`.toLowerCase().includes(q.toLowerCase()))
      .map((p) => childProduct(p, childId));
    return { items, pageToken: null, total: items.length };
  },
  wishes(childId: string): KidWish[] {
    return world.wishes
      .filter((w) => w.childId === childId)
      .map((w) => {
        const p = world.catalog.find((x) => x.id === w.productId);
        return { productId: w.productId, status: w.status, product: p ? childProduct(p, childId) : null, createdAt: w.createdAt };
      });
  },
  wish(childId: string, productId: string) {
    if (!world.wishes.some((w) => w.childId === childId && w.productId === productId)) world.wishes = [...world.wishes, { childId, productId, status: 'open', createdAt: NOW }];
  },
  parentWishes(): ParentWish[] {
    return world.wishes.map((w) => {
      const p = world.catalog.find((x) => x.id === w.productId);
      const child = world.profiles.find((c) => c.id === w.childId);
      return {
        childId: w.childId, childName: child?.name ?? '', productId: w.productId, status: w.status, createdAt: w.createdAt,
        product: p ? { id: p.id, name: p.name, brandName: p.brandName, priceMinor: p.priceMinor, currency: 'TRY', images: p.images, series: p.series } : null,
      };
    });
  },
  setWishStatus(childId: string, productId: string, status: 'open' | 'bought') {
    world.wishes = world.wishes.map((w) => (w.childId === childId && w.productId === productId ? { ...w, status } : w));
  },
  friends: (childId: string): KidFriend[] => world.friends.filter((f) => f.childId === childId).map(({ friendshipId, name, avatar, since }) => ({ friendshipId, name, avatar, since })),
  friendCode: (): FriendCode => ({ code: 'DFN4-K7QX', expiresAt: '2027-01-01T10:00:00Z' }),
  acceptCode(childId: string, code: string): KidFriend {
    if (code.replace(/[^A-Z0-9]/gi, '').length !== 8) throw new ApiError('http', 404, { status: 404, code: 'friend_code_invalid' });
    const friend = { friendshipId: `fr_${world.friends.length + 1}`, childId, name: 'Mert', avatar: 'whale' as const, since: NOW, sharing: false, shelf: [] };
    world.friends = [...world.friends, friend];
    return { friendshipId: friend.friendshipId, name: friend.name, avatar: friend.avatar, since: NOW };
  },
  removeFriend(childId: string, friendshipId: string) {
    world.friends = world.friends.filter((f) => !(f.childId === childId && f.friendshipId === friendshipId));
  },
  shelf(childId: string, friendshipId: string): KidFriendShelf {
    const f = world.friends.find((x) => x.childId === childId && x.friendshipId === friendshipId);
    if (!f) throw notFound();
    return { friend: { friendshipId: f.friendshipId, name: f.name, avatar: f.avatar, since: f.since }, sharingEnabled: f.sharing, items: f.sharing ? f.shelf : [] };
  },
  heart(childId: string, friendshipId: string, itemId: string, on: boolean) {
    world.friends = world.friends.map((f) =>
      f.childId === childId && f.friendshipId === friendshipId
        ? { ...f, shelf: f.shelf.map((i) => (i.id === itemId && i.heartedByMe !== on ? { ...i, heartedByMe: on, hearts: i.hearts + (on ? 1 : -1) } : i)) }
        : f,
    );
  },
};
