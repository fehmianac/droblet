import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { apiRequest } from '@/api/client';
import type { BeautyFields, BeautyItem, BeautyTips } from '@/api/contracts/beauty';
import { fromSource } from '@/api/dataSource';
import { ApiError } from '@/api/errors';
import { fromBeautyFields, toBeautyItem, toBeautyTips, type BeautyItemWire, type BeautyTipsWire } from '@/api/wire/beauty';
import { uploadItemPhotos } from '@/features/wardrobe/mutations';
import {
  fixtureBeautyDelete,
  fixtureBeautyGet,
  fixtureBeautyList,
  fixtureBeautySave,
  fixtureBeautyStart,
  fixtureBeautyTips,
} from '@/fixtures/beauty';
import { ulid } from '@/lib/ids';

export const beautyKeys = {
  all: ['beauty'] as const,
  list: ['beauty', 'list'] as const,
  item: (id: string) => ['beauty', 'item', id] as const,
  tips: (lookId: string) => ['beauty', 'tips', lookId] as const,
};

/** How often a recognising draft is asked again (one vision call on the server's fast model). */
export const BEAUTY_POLL_MS = 1500;

/** 10g Güzellik çantası — `GET v1/tenant/beauty`: the saved products, newest first. */
export function useBeautyItems({ enabled = true }: { enabled?: boolean } = {}) {
  return useQuery({
    queryKey: beautyKeys.list,
    enabled,
    queryFn: () =>
      fromSource<BeautyItem[]>('wardrobe', () => fixtureBeautyList(), async () => (await apiRequest<BeautyItemWire[]>('v1/tenant/beauty')).map(toBeautyItem)),
  });
}

/**
 * One product or draft — `GET v1/tenant/beauty/{id}`; polled while it is being recognised. A new id (a product
 * entered without a photo) answers 404: `null`, the form starts empty.
 */
export function useBeautyItem(id: string, { isNew = false }: { isNew?: boolean } = {}) {
  return useQuery({
    queryKey: beautyKeys.item(id),
    enabled: Boolean(id) && !isNew,
    queryFn: async () => {
      try {
        return await fromSource<BeautyItem | null>(
          'wardrobe',
          () => fixtureBeautyGet(id),
          async () => toBeautyItem(await apiRequest<BeautyItemWire>(`v1/tenant/beauty/${id}`)),
        );
      } catch (e) {
        if (e instanceof ApiError && e.status === 404) return null;
        throw e;
      }
    },
    refetchInterval: (query) => (query.state.data?.status === 'recognizing' ? BEAUTY_POLL_MS : false),
    meta: { persist: false },
  });
}

/**
 * 12g: the photo goes up through the item upload (`POST v1/tenant/item/upload-url`), then `POST v1/tenant/beauty`
 * starts the recognition (or keeps the photo only, `manual`). Returns the draft.
 */
export function useStartBeauty() {
  const client = useQueryClient();
  return useMutation<BeautyItem, unknown, { localUri: string; manual?: boolean }>({
    mutationFn: ({ localUri, manual = false }) =>
      fromSource<BeautyItem>(
        'wardrobe',
        () => fixtureBeautyStart(ulid(), manual),
        async () => {
          const [uploadId] = await uploadItemPhotos([localUri]);
          if (!uploadId) throw new ApiError('http', 500, null);
          return toBeautyItem(await apiRequest<BeautyItemWire>('v1/tenant/beauty', { method: 'POST', body: { uploadId, requestId: ulid(), manual } }));
        },
      ),
    onSuccess: (draft) => client.setQueryData(beautyKeys.item(draft.id), draft),
  });
}

/** `PUT v1/tenant/beauty/{id}`: the form puts the product in the bag. */
export function useSaveBeauty() {
  const client = useQueryClient();
  return useMutation<BeautyItem, unknown, { id: string; fields: BeautyFields; baseVersion?: number }>({
    mutationFn: ({ id, fields, baseVersion }) =>
      fromSource<BeautyItem>(
        'wardrobe',
        () => fixtureBeautySave(id, fields),
        async () => {
          return toBeautyItem(await apiRequest<BeautyItemWire>(`v1/tenant/beauty/${id}`, { method: 'PUT', body: fromBeautyFields(fields, baseVersion) }));
        },
      ),
    onSuccess: (saved) => {
      // The PUT answer carries no refill: the detail asks again.
      client.setQueryData(beautyKeys.item(saved.id), saved);
      void client.invalidateQueries({ queryKey: beautyKeys.item(saved.id) });
      void client.invalidateQueries({ queryKey: beautyKeys.list });
      void client.invalidateQueries({ queryKey: ['beauty', 'tips'] });
    },
  });
}

/** `DELETE v1/tenant/beauty/{id}` — "Çantamdan çıkar"; the photo goes too. */
export function useDeleteBeauty() {
  const client = useQueryClient();
  return useMutation<void, unknown, string>({
    mutationFn: (id) =>
      fromSource<void>(
        'wardrobe',
        () => fixtureBeautyDelete(id),
        async () => {
          await apiRequest<void>(`v1/tenant/beauty/${id}`, { method: 'DELETE' });
        },
      ),
    onSuccess: (_, id) => {
      client.setQueryData<BeautyItem[]>(beautyKeys.list, (list) => list?.filter((b) => b.id !== id));
      client.removeQueries({ queryKey: beautyKeys.item(id) });
      void client.invalidateQueries({ queryKey: beautyKeys.list });
      void client.invalidateQueries({ queryKey: ['beauty', 'tips'] });
    },
  });
}

/**
 * 14g "Bu kombinle şunu dene" — `GET v1/tenant/look/{id}/beauty-tips`: a lipstick, a nail polish and a perfume for the
 * look, rule based on the server (no AI call): the bag first, then the store. Empty when nothing fits.
 */
export function useLookBeautyTips(lookId: string | null | undefined, { enabled = true }: { enabled?: boolean } = {}) {
  return useQuery({
    queryKey: beautyKeys.tips(lookId ?? ''),
    enabled: Boolean(lookId) && enabled,
    queryFn: () =>
      fromSource<BeautyTips>(
        'wardrobe',
        () => fixtureBeautyTips(lookId ?? ''),
        async () => toBeautyTips(await apiRequest<BeautyTipsWire>(`v1/tenant/look/${lookId}/beauty-tips`)),
      ),
    staleTime: 5 * 60_000,
    meta: { persist: false },
  });
}
