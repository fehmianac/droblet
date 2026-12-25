import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { apiRequest, type RequestOptions } from '@/api/client';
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
  KidsState,
  KidShelf,
  KidWish,
  KidWishStatus,
  NewChild,
  ParentWish,
  PinAnswer,
} from '@/api/contracts/kids';
import { fromSource, queryString } from '@/api/dataSource';
import { ApiError } from '@/api/errors';
import { uploadItemPhotos } from '@/features/wardrobe/mutations';
import { kidsFixtures } from '@/fixtures/kids';
import { ulid } from '@/lib/ids';

import { childModeStore } from './mode';

export const kidsKeys = {
  all: ['kids'] as const,
  state: ['kids', 'state'] as const,
  parentWishes: ['kids', 'parent-wishes'] as const,
  child: (childId: string) => ['kids', 'child', childId] as const,
  items: (childId: string) => ['kids', 'child', childId, 'items'] as const,
  item: (childId: string, id: string) => ['kids', 'child', childId, 'item', id] as const,
  shelves: (childId: string) => ['kids', 'child', childId, 'shelves'] as const,
  outfit: (childId: string, occasion: KidOccasion, seed: number) => ['kids', 'child', childId, 'outfit', occasion, seed] as const,
  catalog: (childId: string, category: KidCategory | null, q: string) => ['kids', 'child', childId, 'catalog', category ?? 'all', q] as const,
  wishes: (childId: string) => ['kids', 'child', childId, 'wishes'] as const,
  friends: (childId: string) => ['kids', 'child', childId, 'friends'] as const,
  shelf: (childId: string, friendshipId: string) => ['kids', 'child', childId, 'shelf', friendshipId] as const,
};

/** How often a recognising draft is asked again (one vision call on the server's fast model). */
export const KID_POLL_MS = 1500;

/** Every kids request: in child mode it carries `X-Droblet-Child` (the server then answers only that child's routes). */
function kidsRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const child = childModeStore.get().mode?.childId;
  return apiRequest<T>(path, { ...options, ...(child ? { child } : {}) });
}

const base = (childId: string) => `v1/tenant/kids/${encodeURIComponent(childId)}`;

// ── Parent: profiles, PIN ───────────────────────────────────────────────────────────────────────────────────────────

/** `GET v1/tenant/kids` (parent only): the feature state and the child profiles. */
export function useKidsState({ enabled = true }: { enabled?: boolean } = {}) {
  return useQuery({
    queryKey: kidsKeys.state,
    enabled,
    queryFn: () => fromSource<KidsState>('kids', () => kidsFixtures.state(), () => kidsRequest<KidsState>('v1/tenant/kids')),
  });
}

/** `POST v1/tenant/kids`: the parent opens a profile (declaration + consent text version; the PIN with the first one). */
export function useCreateChild() {
  const client = useQueryClient();
  return useMutation<ChildProfile, unknown, NewChild>({
    mutationFn: (input) =>
      fromSource<ChildProfile>('kids', () => kidsFixtures.create(input), () => kidsRequest<ChildProfile>('v1/tenant/kids', { method: 'POST', body: input })),
    onSuccess: () => void client.invalidateQueries({ queryKey: kidsKeys.state }),
  });
}

/** `PUT v1/tenant/kids/{childId}` (parent only): the sharing switch. */
export function useUpdateChild() {
  const client = useQueryClient();
  return useMutation<ChildProfile, unknown, { childId: string; sharingEnabled: boolean }>({
    mutationFn: ({ childId, sharingEnabled }) =>
      fromSource<ChildProfile>(
        'kids',
        () => kidsFixtures.update(childId, { sharingEnabled }),
        () => kidsRequest<ChildProfile>(base(childId), { method: 'PUT', body: { sharingEnabled } }),
      ),
    onSuccess: () => void client.invalidateQueries({ queryKey: kidsKeys.state }),
  });
}

/** `DELETE v1/tenant/kids/{childId}` (parent only): the closet, collection, wishes and friendships go too. */
export function useDeleteChild() {
  const client = useQueryClient();
  return useMutation<void, unknown, string>({
    mutationFn: (childId) => fromSource<void>('kids', () => kidsFixtures.remove(childId), () => kidsRequest<void>(base(childId), { method: 'DELETE' })),
    onSuccess: (_, childId) => {
      client.removeQueries({ queryKey: kidsKeys.child(childId) });
      void client.invalidateQueries({ queryKey: kidsKeys.state });
      void client.invalidateQueries({ queryKey: kidsKeys.parentWishes });
    },
  });
}

function pinAnswer(e: unknown): PinAnswer {
  if (e instanceof ApiError && (e.status === 403 || e.status === 429)) {
    const problem = (e.problem ?? {}) as { attemptsLeft?: number; lockedUntil?: string | null };
    return { ok: false, locked: e.status === 429, attemptsLeft: problem.attemptsLeft ?? 0, lockedUntil: problem.lockedUntil ?? null };
  }
  throw e;
}

/** `POST v1/tenant/kids/pin/verify`: leaving child mode. A wrong PIN answers attempts left; five wrong lock it. */
export async function verifyPin(pin: string): Promise<PinAnswer> {
  return fromSource<PinAnswer>(
    'kids',
    () => kidsFixtures.verifyPin(pin),
    async () => {
      try {
        await kidsRequest<void>('v1/tenant/kids/pin/verify', { method: 'POST', body: { pin } });
        return { ok: true };
      } catch (e) {
        return pinAnswer(e);
      }
    },
  );
}

/** `PUT v1/tenant/kids/pin` (parent only). */
export async function changePin(currentPin: string, newPin: string): Promise<PinAnswer> {
  return fromSource<PinAnswer>(
    'kids',
    () => {
      const answer = kidsFixtures.verifyPin(currentPin);
      return answer;
    },
    async () => {
      try {
        await kidsRequest<void>('v1/tenant/kids/pin', { method: 'PUT', body: { currentPin, newPin } });
        return { ok: true };
      } catch (e) {
        return pinAnswer(e);
      }
    },
  );
}

// ── The child's closet ──────────────────────────────────────────────────────────────────────────────────────────────

export function useKidItems(childId: string) {
  return useQuery({
    queryKey: kidsKeys.items(childId),
    enabled: Boolean(childId),
    queryFn: () => fromSource<KidItem[]>('kids', () => kidsFixtures.items(childId), () => kidsRequest<KidItem[]>(`${base(childId)}/item`)),
  });
}

/** One piece or draft; polled while it is being recognised. A new id (entered by hand) answers 404 → `null`. */
export function useKidItem(childId: string, id: string, { isNew = false }: { isNew?: boolean } = {}) {
  return useQuery({
    queryKey: kidsKeys.item(childId, id),
    enabled: Boolean(childId && id) && !isNew,
    queryFn: async () => {
      try {
        return await fromSource<KidItem | null>('kids', () => kidsFixtures.item(childId, id), () => kidsRequest<KidItem>(`${base(childId)}/item/${id}`));
      } catch (e) {
        if (e instanceof ApiError && e.status === 404) return null;
        throw e;
      }
    },
    refetchInterval: (query) => (query.state.data?.status === 'recognizing' ? KID_POLL_MS : false),
    meta: { persist: false },
  });
}

/**
 * The item photo goes up through the item upload (in child mode with the child header), then `POST …/item` starts the
 * recognition. A photo of the ITEM only: one with a person is deleted by the server at once (`personInPhoto`).
 */
export function useStartKidItem(childId: string) {
  const client = useQueryClient();
  return useMutation<KidItem, unknown, { localUri: string; manual?: boolean }>({
    mutationFn: ({ localUri, manual = false }) =>
      fromSource<KidItem>(
        'kids',
        () => kidsFixtures.start(childId, ulid()),
        async () => {
          const child = childModeStore.get().mode?.childId;
          const [uploadId] = await uploadItemPhotos([localUri], child ? { child } : {});
          if (!uploadId) throw new ApiError('http', 500, null);
          return kidsRequest<KidItem>(`${base(childId)}/item`, { method: 'POST', body: { uploadId, requestId: ulid(), manual } });
        },
      ),
    onSuccess: (draft) => client.setQueryData(kidsKeys.item(childId, draft.id), draft),
  });
}

export function useSaveKidItem(childId: string) {
  const client = useQueryClient();
  return useMutation<KidItem, unknown, { id: string; fields: KidItemFields; baseVersion?: number }>({
    mutationFn: ({ id, fields, baseVersion }) =>
      fromSource<KidItem>(
        'kids',
        () => kidsFixtures.save(childId, id, fields),
        () => kidsRequest<KidItem>(`${base(childId)}/item/${id}`, { method: 'PUT', body: { ...fields, ...(baseVersion ? { baseVersion } : {}) } }),
      ),
    onSuccess: (saved) => {
      client.setQueryData(kidsKeys.item(childId, saved.id), saved);
      void client.invalidateQueries({ queryKey: kidsKeys.child(childId) });
    },
  });
}

export function useDeleteKidItem(childId: string) {
  const client = useQueryClient();
  return useMutation<void, unknown, string>({
    mutationFn: (id) => fromSource<void>('kids', () => kidsFixtures.removeItem(childId, id), () => kidsRequest<void>(`${base(childId)}/item/${id}`, { method: 'DELETE' })),
    onSuccess: (_, id) => {
      client.removeQueries({ queryKey: kidsKeys.item(childId, id) });
      void client.invalidateQueries({ queryKey: kidsKeys.child(childId) });
    },
  });
}

export function useAddFromCatalog(childId: string) {
  const client = useQueryClient();
  return useMutation<KidItem, unknown, string>({
    mutationFn: (productId) =>
      fromSource<KidItem>(
        'kids',
        () => kidsFixtures.fromCatalog(childId, productId),
        () => kidsRequest<KidItem>(`${base(childId)}/item/from-catalog`, { method: 'POST', body: { productId } }),
      ),
    onSuccess: () => void client.invalidateQueries({ queryKey: kidsKeys.child(childId) }),
  });
}

/** Koleksiyonum: shelves by brand and series with the series' missing pieces. */
export function useKidShelves(childId: string) {
  return useQuery({
    queryKey: kidsKeys.shelves(childId),
    enabled: Boolean(childId),
    queryFn: () => fromSource<KidShelf[]>('kids', () => kidsFixtures.shelves(childId), () => kidsRequest<KidShelf[]>(`${base(childId)}/collection`)),
  });
}

/** Kombinim: rule based on the server (no AI); toys, figures and cosmetics never enter. */
export function useKidOutfit(childId: string, occasion: KidOccasion, seed: number) {
  return useQuery({
    queryKey: kidsKeys.outfit(childId, occasion, seed),
    enabled: Boolean(childId),
    queryFn: () =>
      fromSource<KidOutfit>('kids', () => kidsFixtures.outfit(childId, occasion, seed), () => kidsRequest<KidOutfit>(`${base(childId)}/outfit${queryString({ occasion, seed })}`)),
  });
}

/** Kids catalog: newest first (never by price), no price on the wire. */
export function useKidCatalog(childId: string, category: KidCategory | null, q: string) {
  return useQuery({
    queryKey: kidsKeys.catalog(childId, category, q),
    enabled: Boolean(childId),
    queryFn: () =>
      fromSource<KidCatalogPage>(
        'kids',
        () => kidsFixtures.catalog(childId, category, q),
        () => kidsRequest<KidCatalogPage>(`${base(childId)}/catalog${queryString({ category, q: q.trim() || undefined, limit: 48 })}`),
      ),
  });
}

// ── Wishes ──────────────────────────────────────────────────────────────────────────────────────────────────────────

export function useKidWishes(childId: string) {
  return useQuery({
    queryKey: kidsKeys.wishes(childId),
    enabled: Boolean(childId),
    queryFn: () => fromSource<KidWish[]>('kids', () => kidsFixtures.wishes(childId), () => kidsRequest<KidWish[]>(`${base(childId)}/wish`)),
  });
}

/** "İsteğe ekle" / "İsteğime ekle": the wish goes to the parent. */
export function useAddWish(childId: string) {
  const client = useQueryClient();
  return useMutation<void, unknown, string>({
    mutationFn: (productId) =>
      fromSource<void>('kids', () => kidsFixtures.wish(childId, productId), async () => {
        await kidsRequest<unknown>(`${base(childId)}/wish`, { method: 'POST', body: { productId } });
      }),
    onSuccess: () => void client.invalidateQueries({ queryKey: kidsKeys.child(childId) }),
  });
}

/** The parent's wish list, with prices (parent only). */
export function useParentWishes() {
  return useQuery({
    queryKey: kidsKeys.parentWishes,
    queryFn: () => fromSource<ParentWish[]>('kids', () => kidsFixtures.parentWishes(), () => kidsRequest<ParentWish[]>('v1/tenant/kids/wish')),
  });
}

export function useSetWishStatus() {
  const client = useQueryClient();
  return useMutation<void, unknown, { childId: string; productId: string; status: KidWishStatus }>({
    mutationFn: ({ childId, productId, status }) =>
      fromSource<void>('kids', () => kidsFixtures.setWishStatus(childId, productId, status), async () => {
        await kidsRequest<unknown>(`${base(childId)}/wish/${encodeURIComponent(productId)}/status`, { method: 'PUT', body: { status } });
      }),
    onSuccess: () => {
      void client.invalidateQueries({ queryKey: kidsKeys.parentWishes });
      void client.invalidateQueries({ queryKey: kidsKeys.state });
    },
  });
}

// ── Friends ─────────────────────────────────────────────────────────────────────────────────────────────────────────

export function useKidFriends(childId: string) {
  return useQuery({
    queryKey: kidsKeys.friends(childId),
    enabled: Boolean(childId),
    queryFn: () => fromSource<KidFriend[]>('kids', () => kidsFixtures.friends(childId), () => kidsRequest<KidFriend[]>(`${base(childId)}/friend`)),
  });
}

/** `POST …/friend-code` (parent only): a one-time code the other parent enters. */
export function useFriendCode(childId: string) {
  return useMutation<FriendCode, unknown, void>({
    mutationFn: () => fromSource<FriendCode>('kids', () => kidsFixtures.friendCode(), () => kidsRequest<FriendCode>(`${base(childId)}/friend-code`, { method: 'POST' })),
  });
}

export function useAcceptFriendCode(childId: string) {
  const client = useQueryClient();
  return useMutation<KidFriend, unknown, string>({
    mutationFn: (code) =>
      fromSource<KidFriend>('kids', () => kidsFixtures.acceptCode(childId, code), () => kidsRequest<KidFriend>(`${base(childId)}/friend`, { method: 'POST', body: { code } })),
    onSuccess: () => {
      void client.invalidateQueries({ queryKey: kidsKeys.friends(childId) });
      void client.invalidateQueries({ queryKey: kidsKeys.state });
    },
  });
}

export function useRemoveFriend(childId: string) {
  const client = useQueryClient();
  return useMutation<void, unknown, string>({
    mutationFn: (friendshipId) =>
      fromSource<void>('kids', () => kidsFixtures.removeFriend(childId, friendshipId), () => kidsRequest<void>(`${base(childId)}/friend/${friendshipId}`, { method: 'DELETE' })),
    onSuccess: () => {
      void client.invalidateQueries({ queryKey: kidsKeys.friends(childId) });
      void client.invalidateQueries({ queryKey: kidsKeys.state });
    },
  });
}

export function useFriendShelf(childId: string, friendshipId: string) {
  return useQuery({
    queryKey: kidsKeys.shelf(childId, friendshipId),
    enabled: Boolean(childId && friendshipId),
    queryFn: () =>
      fromSource<KidFriendShelf>('kids', () => kidsFixtures.shelf(childId, friendshipId), () => kidsRequest<KidFriendShelf>(`${base(childId)}/friend/${friendshipId}/shelf`)),
  });
}

/** "Kalp bırak" / take it back: the only thing a friend can leave — no messages, no comments. */
export function useHeart(childId: string, friendshipId: string) {
  const client = useQueryClient();
  return useMutation<void, unknown, { itemId: string; on: boolean }>({
    mutationFn: ({ itemId, on }) =>
      fromSource<void>('kids', () => kidsFixtures.heart(childId, friendshipId, itemId, on), async () => {
        await kidsRequest<unknown>(`${base(childId)}/friend/${friendshipId}/item/${itemId}/heart`, { method: on ? 'PUT' : 'DELETE' });
      }),
    onSuccess: () => void client.invalidateQueries({ queryKey: kidsKeys.shelf(childId, friendshipId) }),
  });
}
