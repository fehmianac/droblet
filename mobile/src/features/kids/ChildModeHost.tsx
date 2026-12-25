import { router } from 'expo-router';
import { useEffect, useRef } from 'react';

/**
 * Çocuk modu switches (docs/api/kids.md §3): once the root layout's guards have flipped, open the child's closet (on
 * entering) or the parent's child profiles (after the right PIN). Navigating from the effect — after the render that
 * flipped the guards — keeps the protected routes from bouncing the navigation back to the old home.
 */
export function ChildModeHost({ childMode, childId }: { childMode: boolean; childId: string | null }) {
  const previous = useRef<string | null>(childId);
  useEffect(() => {
      if (previous.current === childId) return;
    const left = previous.current !== null && childId === null;
    previous.current = childId;
    if (childMode) router.replace('/child');
    else if (left) router.replace('/kids');
  }, [childMode, childId]);
  return null;
}
