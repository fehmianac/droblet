import { isBottomSize, isShoeSize, normalizeSize, pickSize, profileSizeFor, sizeFieldOf } from './sizes';

describe('automatic size (§3.1)', () => {
  it('takes the profile size of the category', () => {
    const profile = { heightCm: 168, size: 'M' as const, bottomSize: '38', shoeSize: '39.5', baseVersion: 1 };
    expect(profileSizeFor(profile, 'jacket')).toBe('M');
    expect(profileSizeFor(profile, 'jeans')).toBe('38');
    expect(profileSizeFor(profile, 'shoes')).toBe('39.5');
    expect(profileSizeFor(profile, 'bag')).toBeNull();
    expect(profileSizeFor({ ...profile, shoeSize: null }, 'shoes')).toBeNull();
    expect(profileSizeFor(null, 'shirt')).toBeNull();
    expect(sizeFieldOf('knit')).toBe('top');
    expect(sizeFieldOf('skirt')).toBe('bottom');
  });

  it('picks the size sold, else the nearest, a tie to the larger', () => {
    expect(pickSize(['S', 'M', 'L'], 'm')).toBe('M');
    expect(pickSize(['XS', 'S', 'L', 'XL'], 'M')).toBe('L');
    expect(pickSize(['XS', 'S'], 'XL')).toBe('S');
    expect(pickSize(['W30', 'W32'], '31')).toBe('W32');
    expect(pickSize(['36', '38'], 'M')).toBeNull();
    expect(pickSize(['Standart'], null)).toBe('Standart');
    expect(pickSize([], 'M')).toBeNull();
  });

  it('validates and normalises the profile sizes', () => {
    expect([isBottomSize('38'), isBottomSize('M'), isBottomSize('12'), isBottomSize('38.5')]).toEqual([true, true, false, false]);
    expect([isShoeSize('38,5'), isShoeSize('38.3'), isShoeSize('60'), isShoeSize('M')]).toEqual([true, false, false, false]);
    expect([normalizeSize('38,5'), normalizeSize(' m '), normalizeSize('w32')]).toEqual(['38.5', 'M', 'W32']);
  });
});
