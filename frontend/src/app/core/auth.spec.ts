import { safeReturnUrl } from './auth';

describe('safeReturnUrl', () => {
  it('keeps in-app paths', () => {
    expect(safeReturnUrl('/book')).toBe('/book');
    expect(safeReturnUrl('/booking/abc?new=1')).toBe('/booking/abc?new=1');
  });

  it('rejects links to other sites', () => {
    expect(safeReturnUrl('https://evil.example')).toBe('/my-bookings');
    expect(safeReturnUrl('//evil.example')).toBe('/my-bookings');
    expect(safeReturnUrl('/\\evil.example')).toBe('/my-bookings');
    expect(safeReturnUrl('javascript:alert(1)')).toBe('/my-bookings');
  });

  it('falls back when missing', () => {
    expect(safeReturnUrl(undefined)).toBe('/my-bookings');
    expect(safeReturnUrl('')).toBe('/my-bookings');
  });
});
