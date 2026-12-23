import AsyncStorage from '@react-native-async-storage/async-storage';
import { act, fireEvent, renderRouter, screen, waitFor } from 'expo-router/testing-library';

import { setBodyProfileFixture } from '@/api/profile';
import { sizePrompt, sizePromptKey } from '@/features/profile/SizePromptHost';

import { creditSheetStore } from '@/features/credits/creditSheetStore';
import { accountFixtures, resetAccountFixtures } from '@/fixtures/account';
import { resetStoreFixtures } from '@/fixtures/store';
import i18n from '@/i18n';

const mockSession = {
  accessToken: 'a',
  refreshToken: 'r',
  expiresAt: Date.now() + 3_600_000,
  user: { id: 'u1', name: 'Damla', email: 'damla@example.com' },
};

jest.mock('expo-secure-store', () => ({
  getItemAsync: jest.fn(async () => JSON.stringify(mockSession)),
  setItemAsync: jest.fn(async () => undefined),
  deleteItemAsync: jest.fn(async () => undefined),
  AFTER_FIRST_UNLOCK: 0,
}));
jest.mock('expo-font', () => ({ ...jest.requireActual('expo-font'), useFonts: () => [true, null] }));
jest.mock('expo-localization', () => ({ getLocales: () => [{ languageCode: 'en' }] }));

const mockEntitlement = {
  tier: 'member',
  plan: 'yearly',
  credits: { monthlyAllowance: 30, remaining: 12, resetsAt: '2026-12-01T00:00:00.000Z' },
};
jest.mock('@/entitlement/useEntitlement', () => ({
  useEntitlement: () => ({ data: mockEntitlement, isError: false, isPending: false, refetch: jest.fn() }),
}));

const mockPicker = {
  launchCameraAsync: jest.fn(async () => ({ canceled: true, assets: null })),
  launchImageLibraryAsync: jest.fn(async () => ({ canceled: true, assets: null })),
};
jest.mock('expo-image-picker', () => ({
  launchCameraAsync: () => mockPicker.launchCameraAsync(),
  launchImageLibraryAsync: () => mockPicker.launchImageLibraryAsync(),
  getCameraPermissionsAsync: async () => ({ granted: true, canAskAgain: true }),
  requestCameraPermissionsAsync: async () => ({ granted: true, canAskAgain: true }),
  getMediaLibraryPermissionsAsync: async () => ({ granted: true }),
}));

const WAIT = { timeout: 4000 };
const settle = () => waitFor(() => new Promise<void>((resolve) => setTimeout(resolve, 500)), { timeout: 2000 });

beforeEach(async () => {
  resetAccountFixtures();
  resetStoreFixtures();
  creditSheetStore.close();
  await AsyncStorage.clear();
  await i18n.changeLanguage('en');
  void accountFixtures;
});

describe('12‴ Bedenini kaydet', () => {
  it('refuses a shoe size outside 33–50', async () => {
    setBodyProfileFixture({ heightCm: 168, weightKg: null, size: 'S', bodyType: null, bottomSize: '38', shoeSize: null, baseVersion: 1 });
    await AsyncStorage.setItem('droblet.onboarding.u1', 'done');
    await renderRouter('./src/app', { initialUrl: '/wardrobe' });
    await waitFor(() => expect(screen.getByText('YOUR WARDROBE')).toBeTruthy(), WAIT);
    await act(async () => sizePrompt.request());
    await waitFor(() => expect(screen.getByTestId('size-prompt')).toBeTruthy(), WAIT);
    await fireEvent.changeText(screen.getByTestId('size-prompt.shoe'), '60');
    await fireEvent.press(screen.getByTestId('size-prompt.save'));
    await waitFor(() => expect(screen.getByText('The shoe size is between 33 and 50 (halves allowed).')).toBeTruthy(), WAIT);
    expect(screen.getByTestId('size-prompt')).toBeTruthy();
  });

  it('asks nothing when 04 was skipped (no body profile)', async () => {
    setBodyProfileFixture(null);
    await AsyncStorage.setItem('droblet.onboarding.u1', 'done');
    await renderRouter('./src/app', { initialUrl: '/wardrobe' });
    await waitFor(() => expect(screen.getByText('YOUR WARDROBE')).toBeTruthy(), WAIT);
    await act(async () => sizePrompt.request());
    await settle();
    expect(screen.queryByTestId('size-prompt')).toBeNull();
    expect(await AsyncStorage.getItem(sizePromptKey('u1'))).toBeNull();
  });
  // Last: its queued PUT is persisted in the background and would be restored by the next render.
  it('opens once after a piece is saved while a size is missing, and saves the three sizes', async () => {
    setBodyProfileFixture({ heightCm: 168, weightKg: null, size: 'S', bodyType: null, bottomSize: null, shoeSize: null, baseVersion: 1 });
    await AsyncStorage.setItem('droblet.onboarding.u1', 'done');
    await renderRouter('./src/app', { initialUrl: '/wardrobe' });
    await waitFor(() => expect(screen.getByText('YOUR WARDROBE')).toBeTruthy(), WAIT);

    await act(async () => sizePrompt.request());
    await waitFor(() => expect(screen.getByTestId('size-prompt')).toBeTruthy(), WAIT);
    await fireEvent.press(screen.getByTestId('size-prompt.top.M'));
    await fireEvent.changeText(screen.getByTestId('size-prompt.bottom'), '38');
    await fireEvent.changeText(screen.getByTestId('size-prompt.shoe'), '39,5');
    await fireEvent.press(screen.getByTestId('size-prompt.save'));

    await waitFor(() => expect(screen.queryByTestId('size-prompt')).toBeNull(), WAIT);
    expect(await AsyncStorage.getItem(sizePromptKey('u1'))).toBe('seen');

    // Once per user on this phone: the next saved piece asks nothing.
    await act(async () => sizePrompt.request());
    await settle();
    expect(screen.queryByTestId('size-prompt')).toBeNull();
  });
});

describe('28d Bedenlerim', () => {
  it('shows the sizes on the Profil row and saves them without touching the height', async () => {
    setBodyProfileFixture({ heightCm: 171, weightKg: null, size: 'S', bodyType: null, bottomSize: '38', shoeSize: '38.5', baseVersion: 1 });
    await AsyncStorage.setItem('droblet.onboarding.u1', 'done');
    await renderRouter('./src/app', { initialUrl: '/my-sizes' });
    await waitFor(() => expect(screen.getByTestId('sizes.shoe').props.value).toBe('38,5'), WAIT);
    expect(screen.queryByTestId('sizes.height')).toBeNull();

    await fireEvent.changeText(screen.getByTestId('sizes.shoe'), '51');
    await fireEvent.press(screen.getByTestId('sizes.save'));
    expect(screen.getByTestId('sizes.error')).toHaveTextContent('The shoe size is between 33 and 50 (halves allowed).');
    await fireEvent.changeText(screen.getByTestId('sizes.shoe'), '39');
    await fireEvent.press(screen.getByTestId('sizes.top.M'));
    await fireEvent.press(screen.getByTestId('sizes.save'));
    await waitFor(() => expect(screen.queryByTestId('sizes.error')).toBeNull(), WAIT);
  });

  it('without a body profile the height is asked too', async () => {
    setBodyProfileFixture(null);
    await AsyncStorage.setItem('droblet.onboarding.u1', 'done');
    await renderRouter('./src/app', { initialUrl: '/my-sizes' });
    await waitFor(() => expect(screen.getByTestId('sizes.height')).toBeTruthy(), WAIT);
    await fireEvent.press(screen.getByTestId('sizes.save'));
    expect(screen.getByTestId('sizes.error')).toBeTruthy();
  });
});
