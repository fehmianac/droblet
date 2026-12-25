import AsyncStorage from '@react-native-async-storage/async-storage';
import { fireEvent, renderRouter, screen, waitFor } from 'expo-router/testing-library';

import { resetBeautyFixtures } from '@/fixtures/beauty';
import { resetFixtureDb } from '@/fixtures/db';
import { resetNotificationFixtures } from '@/fixtures/notifications';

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
  launchImageLibraryAsync: jest.fn(async () => ({ canceled: false, assets: [{ uri: 'file:///lib/lipstick.jpg', width: 1200, height: 1600 }] })),
};
jest.mock('@/features/photos/preparePhoto', () => ({
  preparePhoto: jest.fn(async (_uri: string, width: number, height: number) => ({ uploadId: 'p1', localUri: 'file:///docs/uploads/p1.jpg', width, height })),
  deleteLocalPhoto: jest.fn(),
}));
jest.mock('expo-image-picker', () => ({
  launchCameraAsync: () => mockPicker.launchCameraAsync(),
  launchImageLibraryAsync: () => mockPicker.launchImageLibraryAsync(),
  getCameraPermissionsAsync: async () => ({ granted: true, canAskAgain: true }),
  requestCameraPermissionsAsync: async () => ({ granted: true, canAskAgain: true }),
  getMediaLibraryPermissionsAsync: async () => ({ granted: true }),
}));

const WAIT = { timeout: 4000 };

beforeEach(async () => {
  resetStoreFixtures();
  resetAccountFixtures();
  resetBeautyFixtures();
  resetFixtureDb();
  resetNotificationFixtures();
  creditSheetStore.close();
  await AsyncStorage.clear();
  await i18n.changeLanguage('en');
  void accountFixtures;
});

async function open(url: string) {
  await AsyncStorage.setItem('droblet.onboarding.u1', 'done');
  await renderRouter('./src/app', { initialUrl: url });
}

describe('Güzellik çantası (10g / 12g / 11g)', () => {
  it('lists the bag by type, apart from the pieces', async () => {
    await open('/wardrobe/beauty');
    await waitFor(() => expect(screen.getByText('3 products')).toBeTruthy(), WAIT);
    expect(screen.getByText('YOUR BEAUTY BAG')).toBeTruthy();
    expect(screen.getByText('Matte Lipstick · Velvet Teddy')).toBeTruthy();
    await fireEvent.press(screen.getByTestId('beauty-filter-fragrance'));
    expect(screen.queryByTestId('beauty-tile-bty_001')).toBeNull();
    expect(screen.getByTestId('beauty-tile-bty_002')).toBeTruthy();
  });

  it('a photo is recognised, the unsure shade is marked, and saving puts it in the bag', async () => {
    await open('/beauty/add');
    await waitFor(() => expect(screen.getByTestId('beauty-add-library')).toBeTruthy(), WAIT);
    await fireEvent.press(screen.getByTestId('beauty-add-library'));

    await waitFor(() => expect(screen.getByTestId('beauty-brand').props.value).toBe('MAC'), WAIT);
    expect(screen.getByText('Shade · not sure')).toBeTruthy();
    expect(screen.getByTestId('beauty-subtype-lipstick')).toBeTruthy();
    await fireEvent.changeText(screen.getByTestId('beauty-amount'), '3 g');
    await fireEvent.press(screen.getByTestId('beauty-save'));

    await waitFor(() => expect(screen.getByText('4 products')).toBeTruthy(), WAIT);
  });

  it('by hand: type and a name are required; a perfume takes no shade', async () => {
    await open('/beauty/add');
    await waitFor(() => expect(screen.getByTestId('beauty-add-manual')).toBeTruthy(), WAIT);
    await fireEvent.press(screen.getByTestId('beauty-add-manual'));
    await waitFor(() => expect(screen.getByTestId('beauty-save')).toBeTruthy(), WAIT);

    await fireEvent.press(screen.getByTestId('beauty-save'));
    expect(screen.getByTestId('beauty-form-error')).toHaveTextContent('Choose the product type.');
    await fireEvent.press(screen.getByTestId('beauty-type-fragrance'));
    expect(screen.queryByTestId('beauty-shade')).toBeNull();
    await fireEvent.press(screen.getByTestId('beauty-save'));
    expect(screen.getByTestId('beauty-form-error')).toHaveTextContent('Enter the brand or the product name.');
    await fireEvent.changeText(screen.getByTestId('beauty-brand'), 'Jo Malone');
    await fireEvent.press(screen.getByTestId('beauty-save'));

    await waitFor(() => expect(screen.getByText('4 products')).toBeTruthy(), WAIT);
  });

  it('the detail shows the shade and removes the product from the bag', async () => {
    await open('/beauty/bty_001');
    await waitFor(() => expect(screen.getByText('Velvet Teddy')).toBeTruthy(), WAIT);
    expect(screen.getByText('Makeup · Lipstick')).toBeTruthy();
    await fireEvent.press(screen.getByTestId('beauty-remove'));
    await waitFor(() => expect(screen.getByTestId('beauty-remove-confirm')).toBeTruthy(), WAIT);
    await fireEvent.press(screen.getByTestId('beauty-remove-confirm'));
    await waitFor(() => expect(screen.getByText('2 products')).toBeTruthy(), WAIT);
  });
});

describe('Güzellik 2. faz (14g / 12g+ / 11g+ / 28d+)', () => {
  it('the form takes the opening day and the shelf life; the type sets the default and fragrance has its sub-types', async () => {
    await open('/beauty/add');
    await waitFor(() => expect(screen.getByTestId('beauty-add-manual')).toBeTruthy(), WAIT);
    await fireEvent.press(screen.getByTestId('beauty-add-manual'));
    await waitFor(() => expect(screen.getByTestId('beauty-lifetime')).toBeTruthy(), WAIT);
    expect(screen.getByText('SHELF LIFE')).toBeTruthy();
    expect(screen.getByTestId('beauty-lifetime-note')).toHaveTextContent('Add the day you opened it and we remind you before it runs out.');

    await fireEvent.press(screen.getByTestId('beauty-type-fragrance'));
    expect(screen.getByTestId('beauty-subtype-edp')).toBeTruthy();
    expect(screen.queryByTestId('beauty-subtype-lipstick')).toBeNull();
    await fireEvent.press(screen.getByTestId('beauty-opened-today'));
    expect(screen.getByTestId('beauty-lifetime-note')).toHaveTextContent('Usually 36 months for Fragrance. We remind you 14 days before it runs out.');
    expect(screen.getByTestId('beauty-lifetime-36').props.accessibilityState?.selected).toBe(true);
    await fireEvent.press(screen.getByTestId('beauty-subtype-edt'));
    await fireEvent.press(screen.getByTestId('beauty-lifetime-12'));
    expect(screen.getByTestId('beauty-lifetime-12').props.accessibilityState?.selected).toBe(true);
    await fireEvent.changeText(screen.getByTestId('beauty-brand'), 'Jo Malone');
    await fireEvent.press(screen.getByTestId('beauty-save'));
    await waitFor(() => expect(screen.getByText('4 products')).toBeTruthy(), WAIT);
  });

  it('the detail shows the shelf life and "Yenile" when the store has the same product', async () => {
    await open('/beauty/bty_001');
    await waitFor(() => expect(screen.getByTestId('beauty-lifetime-card')).toBeTruthy(), WAIT);
    expect(screen.getByText('Use by')).toBeTruthy();
    expect(screen.getByText('The store has the same one')).toBeTruthy();
    await fireEvent.press(screen.getByTestId('beauty-refill'));
    await waitFor(() => expect(screen.queryByTestId('beauty-lifetime-card')).toBeNull(), WAIT);
  });

  it('a product without an opening day has no shelf-life card', async () => {
    await open('/beauty/bty_002');
    await waitFor(() => expect(screen.getByText('Wood Sage & Sea Salt')).toBeTruthy(), WAIT);
    expect(screen.queryByTestId('beauty-lifetime-card')).toBeNull();
    expect(screen.queryByTestId('beauty-refill')).toBeNull();
  });

  it('the look detail suggests a lipstick, a nail polish and a perfume — the bag first, then the store', async () => {
    await open('/look/look_lacivert_blazer');
    await waitFor(() => expect(screen.getByTestId('look-beauty-tips')).toBeTruthy(), WAIT);
    expect(screen.getByText('TRY THIS WITH THE LOOK')).toBeTruthy();
    expect(screen.getByText('LIPSTICK · IN YOUR BAG')).toBeTruthy();
    expect(screen.getByText('NAIL POLISH · IN THE STORE')).toBeTruthy();
    expect(screen.getByText('PERFUME · IN YOUR BAG')).toBeTruthy();
    expect(screen.getByText('A contrast to the lacivert piece')).toBeTruthy();
    expect(screen.getByText('A soft shade for the day')).toBeTruthy();
    expect(screen.getByText('Buy')).toBeTruthy();
    await fireEvent.press(screen.getByTestId('beauty-tip-lipstick'));
    await waitFor(() => expect(screen.getByText('Velvet Teddy')).toBeTruthy(), WAIT);
  });

  it('the inbox names the product from the bag, offers the refill, and says when it is gone', async () => {
    resetNotificationFixtures({ beautyRefill: true });
    await open('/notifications');
    await waitFor(() => expect(screen.getByText('MAC Matte Lipstick is running out')).toBeTruthy(), WAIT);
    expect(screen.getByText('Its shelf life ends on 2 January.')).toBeTruthy();
    expect(screen.getByTestId('notification-refill-notif_beauty_1')).toBeTruthy();
    expect(screen.getByText('The product is no longer in your bag.')).toBeTruthy();
    expect(screen.queryByTestId('notification-refill-notif_beauty_2')).toBeNull();
    expect(screen.getByText('Beauty product reminders')).toBeTruthy();
    await fireEvent.press(screen.getByTestId('notification-notif_beauty_1'));
    await waitFor(() => expect(screen.getByTestId('beauty-lifetime-card')).toBeTruthy(), WAIT);
  });
});
