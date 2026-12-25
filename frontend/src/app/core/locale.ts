export type AppLocale = 'ar' | 'en';

export const SUPPORTED_LOCALES: readonly AppLocale[] = ['ar', 'en'];

export function toAppLocale(localeId: string): AppLocale {
  return localeId.startsWith('en') ? 'en' : 'ar';
}

export function directionFor(locale: AppLocale): 'rtl' | 'ltr' {
  return locale === 'ar' ? 'rtl' : 'ltr';
}

/**
 * Each locale is a separate build served under /ar/ or /en/.
 * Switching language means loading the same path under the other prefix.
 */
export function pathForLocale(currentPath: string, target: AppLocale): string {
  const withoutPrefix = currentPath.replace(/^\/(ar|en)(?=\/|$)/, '');
  return `/${target}${withoutPrefix || '/'}`;
}
