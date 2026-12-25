import { ApiErrorCode } from './api';

/** User-facing text for API errors, translated at build time. */
export function errorMessage(code: ApiErrorCode): string {
  switch (code) {
    case 'slot_unavailable':
      return $localize`:@@errSlotUnavailable:للأسف تم حجز هذا الموعد للتو. من فضلك اختر موعدًا آخر.`;
    case 'change_window_closed':
      return $localize`:@@errChangeWindowClosed:لم يعد من الممكن تعديل هذا الحجز.`;
    case 'not_active':
      return $localize`:@@errNotActive:هذا الحجز لم يعد نشطًا.`;
    case 'limit_reached':
      return $localize`:@@errLimitReached:لديك بالفعل الحد الأقصى من الجلسات القادمة (ساعتان). يمكنك الحجز مرة أخرى بعد انتهاء جلستك أو إلغائها.`;
    case 'not_found':
      return $localize`:@@errNotFound:لم نجد هذا الحجز. تأكد من الرابط.`;
    case 'validation':
      return $localize`:@@errValidation:من فضلك راجع البيانات المدخلة.`;
    case 'rate_limited':
      return $localize`:@@errRateLimited:محاولات كثيرة. انتظر دقيقة ثم حاول مرة أخرى.`;
    default:
      return $localize`:@@errNetwork:حدث خطأ في الاتصال. حاول مرة أخرى.`;
  }
}
