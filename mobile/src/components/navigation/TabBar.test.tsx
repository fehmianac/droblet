import { fireEvent, render, screen, within } from '@testing-library/react-native';
import { isGlassEffectAPIAvailable, isLiquidGlassAvailable } from 'expo-glass-effect';
import { StyleSheet } from 'react-native';

import '@/i18n';
import { glassTones, sizes } from '@/theme/tokens';

import { ChildTabBar } from '@/features/kids/ChildTabBar';

import { TabBarView } from './TabBar';
import { glassBarBottom, TabBarSpacer } from './tabBarOverlap';

jest.mock('react-native-safe-area-context', () => ({
  ...jest.requireActual('react-native-safe-area-context'),
  useSafeAreaInsets: () => ({ top: 0, bottom: 0, left: 0, right: 0 }),
}));

describe('tab bar (TasarimSistemi: 86 high, centre Stilist 56 raised 18)', () => {
  it('keeps the design-system measures', () => {
    expect(sizes.tabBar).toBe(86);
    expect(sizes.tabBarCenterButton).toBe(56);
    expect(sizes.tabBarCenterRaise).toBe(18);
  });

  it('shows four labelled tabs around an unlabelled Stilist button', async () => {
    const onPress = jest.fn();
    await render(<TabBarView active="index" onPress={onPress} />);

    for (const label of ['Feed', 'Wardrobe', 'Discover', 'Profile']) expect(screen.getByText(label)).toBeTruthy();
    // The centre button is announced but carries no visible label on the canvas.
    expect(screen.queryByText('Stylist')).toBeNull();
    const stylist = screen.getByLabelText('Stylist');
    expect(stylist.props.style).toEqual(expect.objectContaining({ marginTop: -18 }));

    expect(screen.getByLabelText('Feed').props.accessibilityState).toEqual({ selected: true });
    expect(screen.getByLabelText('Wardrobe').props.accessibilityState).toEqual({ selected: false });

    await fireEvent.press(stylist);
    await fireEvent.press(screen.getByLabelText('Discover'));
    expect(onPress.mock.calls.map((c) => c[0])).toEqual(['stylist', 'discover']);
  });

  it('is 86 high without a bottom inset', async () => {
    await render(<TabBarView active={null} onPress={() => undefined} />);
    expect(screen.getByTestId('tab-bar').props.style).toEqual(expect.objectContaining({ height: 86 }));
  });
});

describe('tab bar on iOS 26+ Liquid Glass (canvas GlassAltMenu: floating capsule + Stilist circle)', () => {
  const setGlass = (on: boolean) => {
    (isLiquidGlassAvailable as jest.Mock).mockReturnValue(on);
    (isGlassEffectAPIAvailable as jest.Mock).mockReturnValue(on);
  };
  afterEach(() => setGlass(false));

  it('paper fallback: in the layout flow, no glass views, no list spacer', async () => {
    await render(
      <>
        <TabBarView active="wardrobe" onPress={() => undefined} />
        <TabBarSpacer />
      </>,
    );
    const bar = StyleSheet.flatten(screen.getByTestId('tab-bar').props.style);
    expect(bar).toEqual(expect.objectContaining({ height: 86 }));
    expect(bar.position).not.toBe('absolute');
    expect(screen.queryByTestId('tab-bar.glass')).toBeNull();
    expect(screen.queryByTestId('tab-bar-spacer')).toBeNull();
  });

  it('glass: a floating 64 capsule with four tabs and a separate 64 Stilist circle; lists clear it', async () => {
    setGlass(true);
    const onPress = jest.fn();
    await render(
      <>
        <TabBarView active="wardrobe" onPress={onPress} />
        <TabBarSpacer />
      </>,
    );
    expect(StyleSheet.flatten(screen.getByTestId('tab-bar').props.style)).toEqual(
      expect.objectContaining({ position: 'absolute', left: 16, right: 16, bottom: 16, height: 64, gap: 12 }),
    );
    expect(screen.getByTestId('tab-bar.glass').props.glassEffectStyle).toBe('regular');

    const capsule = within(screen.getByTestId('tab-bar.capsule'));
    for (const label of ['Feed', 'Wardrobe', 'Discover', 'Profile']) expect(capsule.getByText(label)).toBeTruthy();
    // Stilist: outside the capsule, no longer raised, still unlabelled.
    expect(capsule.queryByLabelText('Stylist')).toBeNull();
    expect(screen.queryByText('Stylist')).toBeNull();
    const stylist = StyleSheet.flatten(screen.getByLabelText('Stylist').props.style);
    expect(stylist).toEqual(expect.objectContaining({ width: 64, height: 64 }));
    expect(stylist.marginTop).toBeUndefined();
    expect(screen.getByTestId('tab.stylist.glass').props.tintColor).toBe(glassTones.inkTint);

    // Only the selected tab carries the pill.
    const pill = (label: string) => StyleSheet.flatten(screen.getByLabelText(label).props.style).backgroundColor;
    expect(screen.getByLabelText('Wardrobe').props.accessibilityState).toEqual({ selected: true });
    expect(pill('Wardrobe')).toBe(glassTones.selected);
    expect(pill('Feed')).toBeUndefined();

    await fireEvent.press(screen.getByLabelText('Discover'));
    await fireEvent.press(screen.getByLabelText('Stylist'));
    expect(onPress.mock.calls.map((c) => c[0])).toEqual(['discover', 'stylist']);

    expect(StyleSheet.flatten(screen.getByTestId('tab-bar-spacer').props.style)).toEqual({ height: 16 + 64 + 16 });
  });

  it('glass: 30 from the bottom over a 34 home-indicator inset', () => {
    expect(glassBarBottom(34)).toBe(30);
    expect(glassBarBottom(0)).toBe(16);
  });

  it('child mode bar: paper by default, glass and floating on iOS 26+', async () => {
    const props = {
      state: {
        index: 0,
        routes: [
          { key: 'k1', name: 'index' },
          { key: 'k2', name: 'collection' },
        ],
      },
      emitter: { emit: jest.fn(() => ({ defaultPrevented: false })) },
      navigateToTab: jest.fn(),
    } as unknown as Parameters<typeof ChildTabBar>[0];
    const view = await render(<ChildTabBar {...props} />);
    expect(screen.queryByTestId('kids-tab-bar.glass')).toBeNull();
    await view.unmount();

    setGlass(true);
    await render(
      <>
        <ChildTabBar {...props} />
        <TabBarSpacer bar="child" />
      </>,
    );
    expect(StyleSheet.flatten(screen.getByTestId('tab-bar-spacer').props.style)).toEqual({ height: 86 });
    expect(StyleSheet.flatten(screen.getByTestId('kids-tab-bar').props.style)).toEqual(
      expect.objectContaining({ position: 'absolute', height: 86 }),
    );
    expect(screen.getByTestId('kids-tab-bar.glass')).toBeTruthy();
  });
});
