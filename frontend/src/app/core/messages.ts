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
    case 'not_started':
      return $localize`:@@errNotStarted:لم يبدأ موعد الجلسة بعد.`;
    case 'unauthorized':
      return $localize`:@@errUnauthorized:انتهت جلسة الدخول. من فضلك سجّل الدخول مرة أخرى.`;
    case 'forbidden':
      return $localize`:@@errForbidden:هذا الحساب لا يمكنه القيام بهذا الإجراء.`;
    case 'email_taken':
      return $localize`:@@errEmailTaken:يوجد حساب بهذا البريد الإلكتروني بالفعل. سجّل الدخول أو استعد كلمة المرور.`;
    case 'weak_password':
      return $localize`:@@errWeakPassword:كلمة المرور يجب أن تكون 8 أحرف على الأقل وتحتوي على رقم.`;
    case 'invalid_credentials':
      return $localize`:@@errInvalidCredentials:البريد الإلكتروني أو كلمة المرور غير صحيحة.`;
    case 'locked_out':
      return $localize`:@@errLockedOut:محاولات خاطئة كثيرة. تم إيقاف الدخول مؤقتًا لمدة 15 دقيقة.`;
    case 'email_not_confirmed':
      return $localize`:@@errEmailNotConfirmed:من فضلك أكّد بريدك الإلكتروني أولًا من الرابط الذي أرسلناه إليك.`;
    case 'invalid_google_token':
      return $localize`:@@errGoogle:تعذّر تسجيل الدخول بحساب جوجل. حاول مرة أخرى.`;
    case 'invalid_link':
      return $localize`:@@errInvalidLink:هذا الرابط غير صالح أو انتهت صلاحيته.`;
    case 'rate_limited':
      return $localize`:@@errRateLimited:محاولات كثيرة. انتظر دقيقة ثم حاول مرة أخرى.`;
    default:
      return $localize`:@@errNetwork:حدث خطأ في الاتصال. حاول مرة أخرى.`;
  }
}
