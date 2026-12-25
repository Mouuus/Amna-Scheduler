import { addDays, formatDay, formatTime, toInternational, todayInCairo, whatsAppLink } from './format';

describe('format helpers', () => {
  it('formats Cairo dates without shifting the day', () => {
    expect(formatDay('2027-01-03', 'en')).toBe('Sunday, January 3');
    expect(formatDay('2027-01-03', 'ar')).toContain('الأحد');
  });

  it('formats times in 12-hour style', () => {
    expect(formatTime('17:00:00', 'en')).toBe('5:00 PM');
    expect(formatTime('10:00:00', 'ar')).toContain('ص');
  });

  it('adds days across month ends', () => {
    expect(addDays('2027-01-31', 1)).toBe('2027-02-01');
    expect(addDays('2026-12-31', 3)).toBe('2027-01-03');
  });

  it('computes today in Cairo, not UTC', () => {
    // 23:30 UTC on 2 Jan is already 3 Jan in Cairo (UTC+2).
    expect(todayInCairo(new Date('2027-01-02T23:30:00Z'))).toBe('2027-01-03');
  });

  it('builds phone links', () => {
    expect(toInternational('01006401392')).toBe('+201006401392');
    expect(whatsAppLink('01006401392', 'مرحبا')).toBe('https://wa.me/201006401392?text=%D9%85%D8%B1%D8%AD%D8%A8%D8%A7');
  });
});
