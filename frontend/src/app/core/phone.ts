import { AbstractControl, ValidationErrors } from '@angular/forms';

/** Mirrors the API: accepts +20 / 0020 / spaces / dashes and returns 01XXXXXXXXX. */
export function normalizePhone(phone: string): string {
  let digits = phone.replace(/\D/g, '');
  if (digits.startsWith('0020')) digits = digits.slice(3);
  else if (digits.startsWith('20') && digits.length === 12) digits = digits.slice(1);
  return digits;
}

export function isEgyptianMobile(phone: string): boolean {
  return /^01[0125]\d{8}$/.test(normalizePhone(phone));
}

export function egyptianMobileValidator(control: AbstractControl<string>): ValidationErrors | null {
  return !control.value || isEgyptianMobile(control.value) ? null : { phone: true };
}
