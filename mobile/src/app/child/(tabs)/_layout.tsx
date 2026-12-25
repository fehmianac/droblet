import { Tabs } from 'expo-router/js-tabs';

import { ChildTabBar } from '@/features/kids/ChildTabBar';

export default function ChildTabsLayout() {
  return (
    <Tabs screenOptions={{ headerShown: false }} tabBar={(props) => <ChildTabBar {...props} />}>
      <Tabs.Screen name="index" />
      <Tabs.Screen name="collection" />
      <Tabs.Screen name="outfit" />
      <Tabs.Screen name="friends" />
      <Tabs.Screen name="wishes" />
    </Tabs>
  );
}
