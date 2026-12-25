import AsyncStorage from '@react-native-async-storage/async-storage';
import { useSyncExternalStore } from 'react';

import type { KidAvatar } from '@/api/contracts/kids';

/**
 * Çocuk modu (docs/api/kids.md §3, canvas CocukProfiller / CocukEbeveynPin): the child whose closet is open on this
 * phone. While it is set the app shows only the child's closet (root layout guard) and every kids request carries
 * `X-Droblet-Child`, so the server answers only that child's routes. It survives an app restart: leaving needs the
 * parent PIN (`POST v1/tenant/kids/pin/verify`), never a relaunch. Kept per signed-in user.
 */
export type ChildMode = { userId: string; childId: string; name: string; avatar: KidAvatar };

const KEY = 'droblet.kids.mode.v1';

type Snapshot = { hydrated: boolean; mode: ChildMode | null };

let snapshot: Snapshot = { hydrated: false, mode: null };
const listeners = new Set<() => void>();

function emit(next: Snapshot) {
  snapshot = next;
  listeners.forEach((l) => l());
}

export const childModeStore = {
  get: (): Snapshot => snapshot,
  /** The child of this user, or null (another account signed in → not in child mode). */
  childOf(userId: string | null): ChildMode | null {
    return userId && snapshot.mode?.userId === userId ? snapshot.mode : null;
  },
  async hydrate() {
    if (snapshot.hydrated) return;
    let mode: ChildMode | null = null;
    try {
      const raw = await AsyncStorage.getItem(KEY);
      mode = raw ? (JSON.parse(raw) as ChildMode) : null;
    } catch {
      mode = null;
    }
    emit({ hydrated: true, mode: snapshot.mode ?? mode });
  },
  async enter(mode: ChildMode) {
    emit({ hydrated: true, mode });
    await AsyncStorage.setItem(KEY, JSON.stringify(mode));
  },
  /** After the right PIN, the child profile's deletion, or sign-out. */
  async leave() {
    emit({ hydrated: true, mode: null });
    await AsyncStorage.removeItem(KEY);
  },
  /** Tests. */
  reset() {
    emit({ hydrated: true, mode: null });
  },
  subscribe(listener: () => void) {
    listeners.add(listener);
    return () => {
      listeners.delete(listener);
    };
  },
};

export function useChildModeSnapshot(): Snapshot {
  return useSyncExternalStore(childModeStore.subscribe, childModeStore.get, childModeStore.get);
}
