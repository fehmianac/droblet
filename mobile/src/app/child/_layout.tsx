import { Redirect, Stack } from 'expo-router';

import { useChildMode } from '@/features/kids/useChildMode';

import { palettes } from '@/theme/tokens';

/** Çocuk modu (docs/api/kids.md §3): the root layout opens only these routes while a child's closet is open. */
export default function ChildLayout() {
  // Outside child mode (a deep link, after the PIN) these routes do not exist: back to the app.
  const mode = useChildMode();
  if (!mode) return <Redirect href="/" />;
  return (
    <Stack screenOptions={{ headerShown: false, contentStyle: { backgroundColor: palettes.light.cream } }}>
      <Stack.Screen name="(tabs)" />
      <Stack.Screen name="item/[id]" />
      <Stack.Screen name="form" options={{ presentation: 'fullScreenModal' }} />
      <Stack.Screen name="catalog" />
      <Stack.Screen name="friend/[friendshipId]" />
    </Stack>
  );
}
