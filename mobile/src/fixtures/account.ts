import type {
  ClosetVisibility,
  HandleAvailability,
  MyPhotos,
  MyProfile,
  NotificationSettings,
  Palette,
  PaletteMismatch,
  ProfileStats,
  PutNotificationSettingsRequest,
  UpdateProfileRequest,
} from '@/api/contracts/account';
import { ApiError } from '@/api/errors';
import { setBodyProfileFixture } from '@/api/profile';
import type { DataExportState } from '@/features/account/dataExport';

import { fixtureDb } from './db';
import { L, SHOWCASE } from './showcase';

// The showcase build starts with a complete body profile (the Bugün / Profil "complete your profile" card stays away).
if (SHOWCASE) setBodyProfileFixture({ heightCm: 168, weightKg: null, size: 'M', bodyType: 'hourglass', baseVersion: 1 });

/**
 * Typed fixtures for Profil (28), Gizlilik ve ayarlar (29) and Renk paletim (30). Values are the
 * design's sample data. Palette colours are analysis output (data), not design tokens.
 */

type State = {
  profile: MyProfile;
  photos: MyPhotos;
  notifications: NotificationSettings;
  palette: 'ready' | 'none' | { pendingUntil: number };
  dataExport: DataExportState;
  verificationResends: number;
};

function initialState(): State {
  return {
    profile: {
      handle: 'damla',
      displayName: 'Damla',
      avatarUrl: null,
      styleTags: ['minimal', 'quiet_luxury', 'office_chic'],
      closetVisibility: 'followers',
      language: null,
      // İstanbul: the stylist / Bugün read the weather of the profile city.
      cityId: '745044',
      baseVersion: 1,
    },
    photos: {
      body: [{ photoId: 'photo_body_1', url: null }],
      face: { photoId: 'photo_face_1', url: null },
      generatedImageCount: 48,
    },
    notifications: { morningReminder: true, morningTimeLocal: '07:30', weeklyEdit: false, friendRatings: false, priceDrop: false, followRequests: false, feedLikesDigest: true, beautyRefill: true, baseVersion: 1 },
    palette: 'ready',
    dataExport: { export: null, canRequest: true, nextRequestAt: null },
    verificationResends: 0,
  };
}

let state = initialState();

/** Test helper: back to the seeded state (optionally without a palette / face photo). */
export function resetAccountFixtures(
  overrides: { palette?: 'ready' | 'none'; facePhoto?: boolean; handle?: string | null; emailVerified?: boolean } = {},
): void {
  state = initialState();
  if (overrides.palette) state.palette = overrides.palette;
  if (overrides.facePhoto === false) state.photos = { ...state.photos, face: null };
  if (overrides.handle !== undefined) state.profile = { ...state.profile, handle: overrides.handle };
  if (overrides.emailVerified !== undefined) state.profile = { ...state.profile, emailVerified: overrides.emailVerified };
}

/** The men's showcase account (canvas 17): Emre's name, handle and men's style tags; the rest is shared. */
export function applyAccountPersona(persona: 'women' | 'men'): void {
  const seed = initialState().profile;
  state.profile =
    persona === 'men'
      ? { ...state.profile, handle: 'emre', displayName: 'Emre', styleTags: ['minimal', 'smart_casual', 'tailored'] }
      : { ...state.profile, handle: seed.handle, displayName: seed.displayName, styleTags: seed.styleTags };
}

const readyPalette: Palette = {
  status: 'ready',
  seasonType: 'warm_autumn',
  tones: [
    { hex: '#7A4E3A', name: { tr: 'Tarçın', en: 'Cinnamon' }, catalogColor: 'brown' },
    { hex: '#A8763E', name: { tr: 'Karamel', en: 'Caramel' }, catalogColor: 'camel' },
    { hex: '#5E6B4E', name: { tr: 'Zeytin', en: 'Olive' }, catalogColor: 'olive' },
    { hex: '#2F3A4F', name: { tr: 'Gece mavisi', en: 'Midnight blue' }, catalogColor: 'navy' },
    { hex: '#C9B79C', name: { tr: 'Kum', en: 'Sand' }, catalogColor: 'beige' },
    { hex: '#8C3B3B', name: { tr: 'Bordo', en: 'Burgundy' }, catalogColor: 'burgundy' },
    { hex: '#E8DCC6', name: { tr: 'Krem', en: 'Cream' }, catalogColor: 'cream' },
    { hex: '#4A3B33', name: { tr: 'Espresso', en: 'Espresso' }, catalogColor: 'brown' },
  ],
  avoid: [
    { hex: '#E7B8D3', name: { tr: 'Şeker pembesi', en: 'Candy pink' }, catalogColor: null },
    { hex: '#9FD3E8', name: { tr: 'Buz mavisi', en: 'Icy blue' }, catalogColor: null },
    { hex: '#C9C9D6', name: { tr: 'Soğuk gri', en: 'Cool grey' }, catalogColor: null },
    { hex: '#F2F2F2', name: { tr: 'Buz beyazı', en: 'Icy white' }, catalogColor: null },
  ],
  wardrobeMatchPercent: 64,
};

const PALETTE_DURATION_MS = 1500;

export const accountFixtures = {
  profile: (): MyProfile => state.profile,
  // The showcase build counts the fixture wardrobe, so Profil matches Gardırop and Looklar.
  stats: (): ProfileStats =>
    SHOWCASE
      ? { itemCount: fixtureDb.items.length, lookCount: fixtureDb.looks.length, followerCount: 12, followingCount: 18, tripCount: 2 }
      : { itemCount: 86, lookCount: 24, followerCount: 12, followingCount: 18, tripCount: 3 },
  setVisibility: (closetVisibility: ClosetVisibility): MyProfile => {
    state.profile = { ...state.profile, closetVisibility, baseVersion: state.profile.baseVersion + 1 };
    return state.profile;
  },

  setDisplayName: (displayName: string): MyProfile => {
    state.profile = { ...state.profile, displayName, baseVersion: state.profile.baseVersion + 1 };
    return state.profile;
  },
  /** Fixture rules: reserved words, taken sample handles, the server's format. */
  handleAvailability: (raw: string): HandleAvailability => {
    const handle = raw.trim().replace(/^@/, '').toLowerCase();
    if (!/^[a-z0-9](?:[a-z0-9._]*[a-z0-9])?$/.test(handle) || handle.length < 3 || handle.length > 30 || handle.includes('..'))
      return { handle, available: false, code: 'handle_invalid' };
    if (['admin', 'droblet', 'support', 'help'].includes(handle)) return { handle, available: false, code: 'handle_reserved' };
    if (handle !== state.profile.handle && ['selin', 'elif', 'zeynep', 'ayse', 'deniz'].includes(handle))
      return { handle, available: false, code: 'handle_taken' };
    return { handle, available: true, code: null };
  },
  setHandle: (handle: string): MyProfile => {
    state.profile = { ...state.profile, handle, baseVersion: state.profile.baseVersion + 1 };
    return state.profile;
  },

  setLanguage: (language: MyProfile['language']): MyProfile => {
    state.profile = { ...state.profile, language, baseVersion: state.profile.baseVersion + 1 };
    return state.profile;
  },

  /** Handles other people already have (the social fixtures' people). */
  takenHandles: ['selin', 'elif', 'zeynep', 'ayse', 'deniz', 'ornek_stilist', 'ornek_editor'],
  /** `avatarUrl` stands in for the uploaded photo: the fixture shows the local file the user picked. */
  updateProfile: (request: UpdateProfileRequest, avatarUrl?: string | null): MyProfile => {
    if (request.handle !== state.profile.handle && accountFixtures.takenHandles.includes(request.handle)) {
      throw new ApiError('http', 409, { status: 409, code: 'handle_taken' });
    }
    state.profile = {
      ...state.profile,
      displayName: request.displayName,
      handle: request.handle,
      avatarUrl: avatarUrl === undefined ? state.profile.avatarUrl : avatarUrl,
      baseVersion: state.profile.baseVersion + 1,
    };
    return state.profile;
  },

  photos: (): MyPhotos => state.photos,
  removePhoto: (kind: 'body' | 'face', photoId: string): void => {
    state.photos =
      kind === 'face'
        ? { ...state.photos, face: null }
        : { ...state.photos, body: state.photos.body.filter((p) => p.photoId !== photoId) };
  },
  deleteAllPhotos: (): void => {
    state.photos = { body: [], face: null, generatedImageCount: 0 };
    state.palette = 'none';
  },

  notifications: (): NotificationSettings => state.notifications,
  setNotifications: (request: PutNotificationSettingsRequest): NotificationSettings => {
    const { clientMutationId: _id, ...settings } = request;
    void _id;
    state.notifications = { ...settings, baseVersion: state.notifications.baseVersion + 1 };
    return state.notifications;
  },

  palette: (): Palette => {
    if (state.palette === 'none') throw new ApiError('http', 404, { status: 404, code: 'palette_not_found' });
    if (state.palette === 'ready') return readyPalette;
    if (Date.now() >= state.palette.pendingUntil) {
      state.palette = 'ready';
      return readyPalette;
    }
    return { status: 'pending' };
  },
  analyzePalette: (): void => {
    if (!state.photos.face) throw new ApiError('http', 422, { status: 422, code: 'face_photo_required' });
    if (state.palette === 'none') state.palette = { pendingUntil: Date.now() + PALETTE_DURATION_MS };
  },
  mismatch: (): PaletteMismatch => ({
    items: [
      { id: 'item_fuchsia_knit', name: L('Fuşya triko'), imageUrl: null, category: 'top', color: 'pink' },
      { id: 'item_icy_shirt', name: L('Buz mavisi gömlek'), imageUrl: null, category: 'top', color: 'blue' },
      { id: 'item_grey_coat', name: L('Soğuk gri kaban'), imageUrl: null, category: 'outerwear', color: 'grey' },
    ],
  }),

  /** The 6-digit code of the sample e-mail is 123456; the link token is accepted as it is. */
  verifyEmail: (code: string | null): void => {
    if (code !== null && code !== '123456') throw new ApiError('http', 400, { status: 400, code: 'invalid_verification_code' });
    state.profile = { ...state.profile, emailVerified: true };
  },
  resendVerification: (): void => {
    state.verificationResends += 1;
  },
  verificationResends: (): number => state.verificationResends,

  dataExport: (): DataExportState => state.dataExport,
  startDataExport: (): DataExportState => {
    if (!state.dataExport.canRequest) throw new ApiError('http', 429, { status: 429, code: 'export_rate_limited' });
    state.dataExport = {
      export: { id: 'export_1', status: 'processing', createdAt: new Date().toISOString(), completedAt: null, expiresAt: null, sizeBytes: null, downloadUrl: null },
      canRequest: false,
      nextRequestAt: null,
    };
    return state.dataExport;
  },
  /** Test helper: the worker finished (the ZIP is ready for 7 days; the next request tomorrow). */
  completeDataExport: (): void => {
    const current = state.dataExport.export;
    if (!current) return;
    const now = Date.now();
    state.dataExport = {
      export: {
        ...current,
        status: 'ready',
        completedAt: new Date(now).toISOString(),
        expiresAt: new Date(now + 7 * 86_400_000).toISOString(),
        sizeBytes: 19_105_000,
        downloadUrl: 'https://s3.test/exports/export_1.zip',
      },
      canRequest: false,
      nextRequestAt: new Date(new Date(current.createdAt).getTime() + 86_400_000).toISOString(),
    };
  },
};
