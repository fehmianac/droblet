import { render, screen, within } from '@testing-library/react-native';
import { isGlassEffectAPIAvailable, isLiquidGlassAvailable } from 'expo-glass-effect';
import { Heart, Plus } from 'lucide-react-native';
import { Text } from 'react-native';

import '@/i18n';

import { BottomSheet } from './BottomSheet';
import { GlassHeaderScope } from './GlassSurface';
import { IconButton } from './IconButton';

jest.mock('react-native-safe-area-context', () => ({
  ...jest.requireActual('react-native-safe-area-context'),
  useSafeAreaInsets: () => ({ top: 0, bottom: 0, left: 0, right: 0 }),
}));

const setGlass = (on: boolean) => {
  (isLiquidGlassAvailable as jest.Mock).mockReturnValue(on);
  (isGlassEffectAPIAvailable as jest.Mock).mockReturnValue(on);
};
afterEach(() => setGlass(false));

/** The glass circle drawn inside an icon button. */
const glassUnder = (label: string) => within(screen.getByLabelText(label)).queryAllByTestId('icon-button.glass');

describe('top-bar icon buttons (canvas GlassUstBar)', () => {
  const bar = () => (
    <GlassHeaderScope>
      <IconButton icon={Heart} accessibilityLabel="Fav" onPress={() => undefined} />
      <IconButton icon={Plus} variant="filled" accessibilityLabel="Add" onPress={() => undefined} />
    </GlassHeaderScope>
  );

  it('stay paper buttons where glass is unavailable', async () => {
    await render(bar());
    expect(glassUnder('Fav')).toHaveLength(0);
    expect(String(screen.getByLabelText('Fav').props.className)).toContain('border-line');
  });

  it('become borderless glass circles in a top bar on iOS 26+, the ink "+" stays ink', async () => {
    setGlass(true);
    await render(bar());
    expect(glassUnder('Fav').length).toBeGreaterThan(0);
    expect(String(screen.getByLabelText('Fav').props.className)).not.toContain('border-line');
    expect(glassUnder('Add')).toHaveLength(0);
    expect(String(screen.getByLabelText('Add').props.className)).toContain('bg-ink');
  });

  it('outside a top bar keep the paper look even on iOS 26+', async () => {
    setGlass(true);
    await render(<IconButton icon={Heart} accessibilityLabel="Fav" onPress={() => undefined} />);
    expect(glassUnder('Fav')).toHaveLength(0);
  });
});

describe('bottom sheet (canvas GlassAltSayfa)', () => {
  it('is opaque paper by default and light glass on iOS 26+', async () => {
    const view = await render(
      <BottomSheet visible onClose={() => undefined} title="Filtrele">
        <Text>Body</Text>
      </BottomSheet>,
    );
    expect(screen.getByTestId('sheet.body').props.glassEffectStyle).toBeUndefined();
    await view.unmount();

    setGlass(true);
    await render(
      <BottomSheet visible onClose={() => undefined} title="Filtrele">
        <Text>Body</Text>
      </BottomSheet>,
    );
    expect(screen.getByTestId('sheet.body').props.glassEffectStyle).toBe('regular');
    expect(screen.getByText('Body')).toBeTruthy();
  });
});
