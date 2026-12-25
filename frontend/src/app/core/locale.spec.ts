import { directionFor, pathForLocale, toAppLocale } from './locale';

describe('locale helpers', () => {
  it('maps locale ids', () => {
    expect(toAppLocale('ar')).toBe('ar');
    expect(toAppLocale('en-US')).toBe('en');
  });

  it('uses rtl for Arabic', () => {
    expect(directionFor('ar')).toBe('rtl');
    expect(directionFor('en')).toBe('ltr');
  });

  it('swaps the locale prefix', () => {
    expect(pathForLocale('/ar/book?d=1', 'en')).toBe('/en/book?d=1');
    expect(pathForLocale('/en/', 'ar')).toBe('/ar/');
    expect(pathForLocale('/', 'en')).toBe('/en/');
    expect(pathForLocale('/arabic', 'en')).toBe('/en/arabic');
  });
});
