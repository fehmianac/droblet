import AsyncStorage from '@react-native-async-storage/async-storage';
import { fireEvent, renderRouter, screen, waitFor } from 'expo-router/testing-library';

import { creditSheetStore } from '@/features/credits/creditSheetStore';
import { childModeStore } from '@/features/kids/mode';
import { resetAccountFixtures } from '@/fixtures/account';
import { resetKidsFixtures } from '@/fixtures/kids';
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

jest.mock('@/features/photos/preparePhoto', () => ({
  preparePhoto: jest.fn(async (_uri: string, width: number, height: number) => ({ uploadId: 'p1', localUri: 'file:///docs/uploads/p1.jpg', width, height })),
  deleteLocalPhoto: jest.fn(),
}));
jest.mock('expo-image-picker', () => ({
  launchCameraAsync: async () => ({ canceled: true, assets: null }),
  launchImageLibraryAsync: async () => ({ canceled: false, assets: [{ uri: 'file:///lib/labubu.jpg', width: 1200, height: 1600 }] }),
  getCameraPermissionsAsync: async () => ({ granted: true, canAskAgain: true }),
  requestCameraPermissionsAsync: async () => ({ granted: true, canAskAgain: true }),
  getMediaLibraryPermissionsAsync: async () => ({ granted: true }),
}));

const WAIT = { timeout: 4000 };
const DEFNE = { userId: 'u1', childId: 'kid_defne', name: 'Defne', avatar: 'bear' as const };

beforeEach(async () => {
  resetStoreFixtures();
  resetAccountFixtures();
  resetKidsFixtures();
  childModeStore.reset();
  creditSheetStore.close();
  await AsyncStorage.clear();
  await i18n.changeLanguage('en');
});

async function open(url: string, { child = false }: { child?: boolean } = {}) {
  await AsyncStorage.setItem('droblet.onboarding.u1', 'done');
  if (child) await childModeStore.enter(DEFNE);
  await renderRouter('./src/app', { initialUrl: url });
}

async function enterPin(pin: string) {
  for (const digit of pin) await fireEvent.press(screen.getByTestId(`kids-pin-key-${digit}`));
}

describe('Çocuk dolabı — parent side', () => {
  it('lists the child profiles and opening one switches to child mode with its own tab bar', async () => {
    await open('/kids');
    await waitFor(() => expect(screen.getByTestId('kids-profile-kid_defne')).toBeTruthy(), WAIT);
    expect(screen.getByText('8 pieces · 2 in the collection')).toBeTruthy();
    expect(screen.getByTestId('kids-profile-kid_can')).toBeTruthy();

    await fireEvent.press(screen.getByTestId('kids-open-kid_defne'));
    await waitFor(() => expect(screen.getByTestId('kids-tab-bar')).toBeTruthy(), WAIT);
    await waitFor(() => expect(screen.getByText("Defne's closet")).toBeTruthy(), WAIT);
    expect(childModeStore.get().mode?.childId).toBe('kid_defne');
  });

  it('a new profile needs a name, a birth year in range, a PIN rule and the parent declaration', async () => {
    resetKidsFixtures({ hasPin: false, profiles: [] });
    await open('/kids/new');
    await waitFor(() => expect(screen.getByTestId('kids-new-submit')).toBeTruthy(), WAIT);
    await fireEvent.changeText(screen.getByTestId('kids-new-name'), 'Ada');
    const year = new Date().getFullYear() - 6;
    await fireEvent.press(screen.getByTestId(`kids-new-year-${year}`));
    await fireEvent.press(screen.getByTestId('kids-new-submit'));
    expect(screen.getByTestId('kids-new-error')).toHaveTextContent('Enter a 4-digit PIN.');
    await fireEvent.changeText(screen.getByTestId('kids-new-pin'), '4321');
    await fireEvent.press(screen.getByTestId('kids-new-submit'));
    expect(screen.getByTestId('kids-new-error')).toHaveTextContent('Tick the box to continue.');
    expect(screen.getByText("I am this child's parent or legal guardian and I have read the privacy notice.")).toBeTruthy();
    await fireEvent.press(screen.getByTestId('kids-new-confirm'));
    await fireEvent.press(screen.getByTestId('kids-new-submit'));
    await waitFor(() => expect(screen.queryByTestId('kids-new-error')).toBeNull(), WAIT);
  });

  it('parental controls show the wish list with prices, the rules and the sharing switch', async () => {
    resetKidsFixtures({ wishes: [{ childId: 'kid_defne', productId: 'kp_zimomo', status: 'open', createdAt: '2026-12-20T10:00:00Z' }] });
    await open('/kids/kid_defne/parent');
    await waitFor(() => expect(screen.getByTestId('kids-parent-wish-kp_zimomo')).toBeTruthy(), WAIT);
    expect(screen.getByText(/1,150/)).toBeTruthy();
    expect(screen.getByText('Only you see the price. Once bought it is marked “Bought”.')).toBeTruthy();
    expect(screen.getByText("“See it on me” is off; the child's photo is never sent to AI")).toBeTruthy();
    await waitFor(() => expect(screen.getByText('Ela')).toBeTruthy(), WAIT);
    await fireEvent.press(screen.getByTestId('kids-parent-bought-kp_zimomo'));
    await waitFor(() => expect(screen.getByText('Bought')).toBeTruthy(), WAIT);
  });
});

describe('Çocuk dolabı — child mode', () => {
  it('only the child routes open: the store redirects back to the closet', async () => {
    await open('/cart', { child: true });
    await waitFor(() => expect(screen.getByTestId('kids-tab-bar')).toBeTruthy(), WAIT);
    expect(screen.queryByTestId('tab-bar')).toBeNull();
  });

  it('leaving needs the parent PIN; a wrong PIN says how many tries are left', async () => {
    await open('/child', { child: true });
    await waitFor(() => expect(screen.getByTestId('kids-parent-lock')).toBeTruthy(), WAIT);
    await fireEvent.press(screen.getByTestId('kids-parent-lock'));
    await waitFor(() => expect(screen.getByTestId('kids-pin-sheet')).toBeTruthy(), WAIT);
    await enterPin('0000');
    await waitFor(() => expect(screen.getByTestId('kids-pin-error')).toHaveTextContent('Wrong PIN. 4 tries left.'), WAIT);
    expect(childModeStore.get().mode).not.toBeNull();
    await enterPin('1234');
    await waitFor(() => expect(childModeStore.get().mode).toBeNull(), WAIT);
  });

  it('the closet shows the shared pieces; clothes stay private', async () => {
    await open('/child', { child: true });
    await waitFor(() => expect(screen.getByText('8 pieces · 4 shared')).toBeTruthy(), WAIT);
    await fireEvent.press(screen.getByTestId('kids-filter-wear'));
    await waitFor(() => expect(screen.getByText('Clothes stay with you only.')).toBeTruthy(), WAIT);
    expect(screen.queryByTestId('kids-item-ki_bear')).toBeNull();
    await fireEvent.press(screen.getByTestId('kids-occasion-school'));
    expect(screen.queryByTestId('kids-item-ki_hoodie')).toBeNull();
    expect(screen.getByTestId('kids-item-ki_polo')).toBeTruthy();
  });

  it('the outfit uses clothes, shoes, the bag and the hair clip — never the toys', async () => {
    await open('/child/outfit', { child: true });
    await waitFor(() => expect(screen.getByTestId('kids-outfit-collage')).toBeTruthy(), WAIT);
    for (const id of ['ki_polo', 'ki_skirt', 'ki_shoes', 'ki_backpack', 'ki_bow']) expect(screen.getByTestId(`kids-outfit-piece-${id}`)).toBeTruthy();
    expect(screen.queryByTestId('kids-outfit-piece-ki_bear')).toBeNull();
    expect(screen.queryByTestId('kids-outfit-piece-ki_labubu')).toBeNull();
    expect(screen.getByText('A child profile has no “See it on me”; the outfit is shown as pieces.')).toBeTruthy();
  });

  it('a series shelf marks the missing pieces and one goes to the wish list', async () => {
    await open('/child/collection', { child: true });
    await waitFor(() => expect(screen.getByTestId('kids-missing-kp_zimomo')).toBeTruthy(), WAIT);
    expect(screen.getByText('My Pop Mart series')).toBeTruthy();
    expect(screen.getByText('My Jellycat shelf')).toBeTruthy();
    await fireEvent.press(screen.getByTestId('kids-missing-wish-kp_zimomo'));
    await waitFor(() => expect(screen.getAllByText('Wished').length).toBeGreaterThan(0), WAIT);
  });

  it('the catalog shows no price', async () => {
    await open('/child/catalog', { child: true });
    await waitFor(() => expect(screen.getByTestId('kids-product-kp_zimomo')).toBeTruthy(), WAIT);
    expect(screen.queryByText(/₺/)).toBeNull();
    expect(screen.getByText('New in')).toBeTruthy();
    expect(screen.getByTestId('kids-product-add-kp_labubu')).toHaveTextContent('In your closet');
  });

  it('a photo is recognised as a figure with its series, marked unsure', async () => {
    await open('/child', { child: true });
    await waitFor(() => expect(screen.getByTestId('kids-add')).toBeTruthy(), WAIT);
    await fireEvent.press(screen.getByTestId('kids-add'));
    await waitFor(() => expect(screen.getByTestId('kids-add-library')).toBeTruthy(), WAIT);
    await fireEvent.press(screen.getByTestId('kids-add-library'));
    await waitFor(() => expect(screen.getByTestId('kids-form-series').props.value).toBe('The Monsters'), WAIT);
    expect(screen.getByText('Series · unsure')).toBeTruthy();
    await fireEvent.press(screen.getByTestId('kids-form-save'));
    await waitFor(() => expect(screen.getByText('9 pieces · 4 shared')).toBeTruthy(), WAIT);
  });

  it("a friend's shelf takes a heart and nothing else", async () => {
    await open('/child/friend/fr_ela', { child: true });
    await waitFor(() => expect(screen.getByTestId('kids-heart-el_bear')).toBeTruthy(), WAIT);
    expect(screen.getByTestId('kids-heart-el_bunny')).toHaveTextContent('You left a heart');
    await fireEvent.press(screen.getByTestId('kids-heart-el_bear'));
    await waitFor(() => expect(screen.getByTestId('kids-heart-el_bear')).toHaveTextContent('You left a heart'), WAIT);
  });
});
