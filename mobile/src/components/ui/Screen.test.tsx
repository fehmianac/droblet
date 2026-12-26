import { fireEvent, render, screen } from '@testing-library/react-native';
import { useContext } from 'react';
import { StyleSheet, Text, View } from 'react-native';

import { Screen, SheetOffsetContext } from './Screen';

jest.mock('react-native-safe-area-context', () => ({
  ...jest.requireActual('react-native-safe-area-context'),
  useSafeAreaInsets: () => ({ top: 62, bottom: 34, left: 0, right: 0 }),
}));
// iPhone 18 Pro.
jest.mock('react-native/Libraries/Utilities/useWindowDimensions', () => ({
  __esModule: true,
  default: () => ({ width: 402, height: 874, scale: 3, fontScale: 1 }),
}));

type Measurable = { measureInWindow: (cb: (x: number, y: number, w: number, h: number) => void) => void };

function Probe() {
  return <Text testID="offset">{String(useContext(SheetOffsetContext))}</Text>;
}

describe('Screen top inset', () => {
  afterEach(() => jest.restoreAllMocks());

  it.each([
    { name: 'full screen', y: 0, height: 874, padding: 62, offset: '0' },
    { name: 'tab root over the 86 paper menu', y: 0, height: 788, padding: 62, offset: '0' },
    { name: 'page sheet that reports its place', y: 72, height: 802, padding: 0, offset: '0' },
    { name: 'page sheet on iOS 27 (y 0, only the height tells)', y: 0, height: 812, padding: 0, offset: '62' },
  ])('$name', async ({ y, height, padding, offset }) => {
    jest.spyOn(View.prototype as unknown as Measurable, 'measureInWindow').mockImplementation((cb) => cb(0, y, 402, height));
    await render(
      <Screen>
        <Probe />
      </Screen>,
    );
    const root = () => screen.getByTestId('offset').parent!;
    await fireEvent(root(), 'layout', { nativeEvent: { layout: { x: 0, y: 0, width: 402, height } } });
    expect(StyleSheet.flatten(root().props.style).paddingTop).toBe(padding);
    expect(screen.getByTestId('offset')).toHaveTextContent(offset);
  });
});
