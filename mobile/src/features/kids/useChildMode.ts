import { useSession } from '@/auth/session';

import { useChildModeSnapshot, type ChildMode } from './mode';

/** The open child of the signed-in parent; null outside child mode (or when another account is signed in). */
export function useChildMode(): ChildMode | null {
  const { mode } = useChildModeSnapshot();
  const session = useSession();
  const userId = session.status === 'signedIn' ? session.user.id : null;
  return userId && mode?.userId === userId ? mode : null;
}
