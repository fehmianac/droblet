import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { apiRequest } from '@/api/client';
import type { BeautyFields, BeautyItem } from '@/api/contracts/beauty';
import { fromSource } from '@/api/dataSource';
import { ApiError } from '@/api/errors';
import { toBeautyItem, type BeautyItemWire, type SaveBeautyWire } from '@/api/wire/beauty';
import { uploadItemPhotos } from '@/features/wardrobe/mutations';
import {
  fixtureBeautyDelete,
  fixtureBeautyGet,
  fixtureBeautyList,
  fixtureBeautySave,
  fixtureBeautyStart,
} from '@/fixtures/beauty';
import { ulid } from '@/lib/ids';

export const beautyKeys = {
  all: ['beauty'] as const,
  list: ['beauty', 'list'] as const,
  item: (id: string) => ['beauty', 'item', id] as const,
};

/** How often a recognising draft is asked again (one vision call on the server's fast model). */
export const BEAUTY_POLL_MS = 1500;

/** 10g Güzellik çantası — `GET v1/tenant/beauty`: the saved products, newest first. */
export function useBeautyItems() {
  return useQuery({
    queryKey: beautyKeys.list,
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
          const body: SaveBeautyWire = { ...fields, ...(baseVersion ? { baseVersion } : {}) };
          return toBeautyItem(await apiRequest<BeautyItemWire>(`v1/tenant/beauty/${id}`, { method: 'PUT', body }));
        },
      ),
    onSuccess: (saved) => {
      client.setQueryData(beautyKeys.item(saved.id), saved);
      void client.invalidateQueries({ queryKey: beautyKeys.list });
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
    },
  });
}
