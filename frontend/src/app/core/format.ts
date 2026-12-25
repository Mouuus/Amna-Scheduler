import { AppLocale } from './locale';

export const CENTER_TIME_ZONE = 'Africa/Cairo';

// ar-EG shows Arabic-Indic digits; en-US gives "10:00 AM".
const intlLocale = (locale: AppLocale) => (locale === 'ar' ? 'ar-EG' : 'en-US');

/** "2027-01-03" → "الأحد ٣ يناير" / "Sunday, January 3". The date is already a Cairo date. */
export function formatDay(date: string, locale: AppLocale, withYear = false): string {
  const [y, m, d] = date.split('-').map(Number);
  return new Intl.DateTimeFormat(intlLocale(locale), {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
    ...(withYear ? { year: 'numeric' } : {}),
    timeZone: 'UTC',
  }).format(new Date(Date.UTC(y, m - 1, d)));
}

/** Short label for the date strip: weekday + day number. */
export function formatDayShort(date: string, locale: AppLocale): { weekday: string; day: string; month: string } {
  const [y, m, d] = date.split('-').map(Number);
  const value = new Date(Date.UTC(y, m - 1, d));
  const part = (options: Intl.DateTimeFormatOptions) =>
    new Intl.DateTimeFormat(intlLocale(locale), { ...options, timeZone: 'UTC' }).format(value);
  return { weekday: part({ weekday: 'short' }), day: part({ day: 'numeric' }), month: part({ month: 'short' }) };
}

/** "17:00:00" → "٥:٠٠ م" / "5:00 PM". */
export function formatTime(time: string, locale: AppLocale): string {
  const [h, m] = time.split(':').map(Number);
  return new Intl.DateTimeFormat(intlLocale(locale), { hour: 'numeric', minute: '2-digit', timeZone: 'UTC' })
    .format(new Date(Date.UTC(2000, 0, 1, h, m)));
}

export function formatPrice(amount: number, locale: AppLocale): string {
  return new Intl.NumberFormat(intlLocale(locale), { maximumFractionDigits: 0 }).format(amount);
}

/** Today's date in Cairo as yyyy-MM-dd. */
export function todayInCairo(now = new Date()): string {
  return new Intl.DateTimeFormat('en-CA', { timeZone: CENTER_TIME_ZONE }).format(now);
}

export function addDays(date: string, days: number): string {
  const [y, m, d] = date.split('-').map(Number);
  return new Date(Date.UTC(y, m - 1, d + days)).toISOString().slice(0, 10);
}

/** Egyptian 01XXXXXXXXX → +201XXXXXXXXX for tel: links. */
export function toInternational(phone: string): string {
  return phone.startsWith('0') ? `+20${phone.slice(1)}` : phone;
}

/** wa.me wants digits only, with country code. */
export function whatsAppLink(phone: string, text: string): string {
  return `https://wa.me/${toInternational(phone).replace(/\D/g, '')}?text=${encodeURIComponent(text)}`;
}
