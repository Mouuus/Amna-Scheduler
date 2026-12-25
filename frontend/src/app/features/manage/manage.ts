import { DOCUMENT } from '@angular/common';
import { Component, LOCALE_ID, computed, effect, inject, input, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Api, Booking, apiErrorCode } from '../../core/api';
import { formatDay, formatPrice, formatTime, toInternational, whatsAppLink } from '../../core/format';
import { buildIcs, downloadIcs } from '../../core/ics';
import { toAppLocale } from '../../core/locale';
import { errorMessage } from '../../core/messages';

type CopyTarget = 'cash' | 'link';

@Component({
  selector: 'app-manage',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './manage.html',
  styleUrl: './manage.scss'
})
export class Manage {
  private readonly api = inject(Api);
  private readonly document = inject(DOCUMENT);
  protected readonly locale = toAppLocale(inject(LOCALE_ID));

  readonly token = input.required<string>();
  /** ?new=1 right after booking, ?moved=1 after rescheduling. */
  readonly new = input<string>();
  readonly moved = input<string>();

  protected readonly booking = signal<Booking | null>(null);
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly copied = signal<CopyTarget | null>(null);
  protected readonly referenceSaved = signal(false);

  protected readonly reference = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(100)] });
  protected readonly referenceForm = new FormGroup({ reference: this.reference });

  protected readonly when = computed(() => {
    const b = this.booking();
    return b
      ? `${formatDay(b.localDate, this.locale, true)} · ${formatTime(b.localStart, this.locale)} – ${formatTime(b.localEnd, this.locale)}`
      : '';
  });
  protected readonly price = computed(() => formatPrice(this.booking()?.priceEgp ?? 0, this.locale));
  protected readonly callHref = computed(() => `tel:${toInternational(this.booking()?.callNumber ?? '')}`);
  protected readonly manageUrl = computed(() => this.document.location.href.split('?')[0]);
  protected readonly whatsAppHref = computed(() => {
    const b = this.booking();
    if (!b?.whatsAppNumber) return null;
    return whatsAppLink(b.whatsAppNumber, $localize`:@@whatsAppAboutBooking:مرحبًا، بخصوص حجزي يوم ${this.when()}:WHEN:`);
  });

  constructor() {
    effect(() => this.load(this.token()));
  }

  private load(token: string): void {
    this.loading.set(true);
    this.api.getBooking(token).subscribe({
      next: b => this.setBooking(b),
      error: err => {
        this.error.set(errorMessage(apiErrorCode(err)));
        this.loading.set(false);
      },
    });
  }

  private setBooking(b: Booking): void {
    this.booking.set(b);
    this.reference.setValue(b.paymentReference ?? '');
    this.loading.set(false);
    this.busy.set(false);
  }

  protected cancel(): void {
    const confirmed = this.document.defaultView?.confirm(
      $localize`:@@cancelConfirm:هل أنت متأكد من إلغاء الحجز؟ سيصبح الموعد متاحًا لغيرك.`);
    if (!confirmed) return;
    this.run(this.api.cancelBooking(this.token()));
  }

  protected saveReference(): void {
    if (this.reference.invalid) {
      this.reference.markAsTouched();
      return;
    }
    this.referenceSaved.set(false);
    this.run(this.api.setPaymentReference(this.token(), this.reference.value.trim()), () => this.referenceSaved.set(true));
  }

  protected async copy(text: string, target: CopyTarget): Promise<void> {
    try {
      await navigator.clipboard.writeText(text);
      this.copied.set(target);
      setTimeout(() => this.copied.set(null), 2000);
    } catch {
      // Clipboard can be blocked (e.g. non-HTTPS); the text is still visible to copy by hand.
    }
  }

  protected addToCalendar(): void {
    const b = this.booking();
    if (!b) return;
    downloadIcs('session.ics', buildIcs({
      uid: b.manageToken,
      startUtc: b.startUtc,
      endUtc: b.endUtc,
      title: $localize`:@@calendarTitle:جلسة - مركز السلام والدعم النفسي`,
      description: $localize`:@@calendarDescription:اتصل على ${b.callNumber}:CALL_NUMBER: في موعد الجلسة.`,
    }));
  }

  private run(request: ReturnType<Api['cancelBooking']>, onSuccess?: () => void): void {
    this.busy.set(true);
    this.error.set(null);
    request.subscribe({
      next: b => {
        this.setBooking(b);
        onSuccess?.();
      },
      error: err => {
        this.error.set(errorMessage(apiErrorCode(err)));
        this.busy.set(false);
        this.load(this.token()); // refresh, e.g. if the change window just closed
      },
    });
  }
}
