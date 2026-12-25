import { isEgyptianMobile, normalizePhone } from './phone';

describe('phone helpers', () => {
  it('normalizes the same formats as the API', () => {
    expect(normalizePhone('+20 115 555 1234')).toBe('01155551234');
    expect(normalizePhone('00201012345678')).toBe('01012345678');
    expect(normalizePhone('010-1234-5678')).toBe('01012345678');
  });

  it('accepts only Egyptian mobile prefixes', () => {
    expect(isEgyptianMobile('01512345678')).toBe(true);
    expect(isEgyptianMobile('01312345678')).toBe(false);
    expect(isEgyptianMobile('0101234567')).toBe(false);
  });
});
