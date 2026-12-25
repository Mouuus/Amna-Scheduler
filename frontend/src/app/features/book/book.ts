import { Component, LOCALE_ID, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { forkJoin, map, of, switchMap, tap } from 'rxjs';
import { Api, PublicInfo, Slot, SlotDay, apiErrorCode } from '../../core/api';
import { AuthService } from '../../core/auth';
import { addDays, formatDay, formatDayShort, formatPrice, formatTime, todayInCairo } from '../../core/format';
import { toAppLocale } from '../../core/locale';
import { errorMessage } from '../../core/messages';
import { egyptianMobileValidator, normalizePhone } from '../../core/phone';
import { toggleSlot, validStarts } from '../../core/selection';

@Component({
  selector: 'app-book',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './book.html',
  styleUrl: './book.scss'
})
export class Book {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);
  protected readonly locale = toAppLocale(inject(LOCALE_ID));

  /** Manage token from ?reschedule=…, when moving an existing booking. */
  readonly reschedule = input<string>();

  protected readonly info = signal<PublicInfo | null>(null);
  protected readonly days = signal<SlotDay[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly selectedDate = signal<string | null>(null);
  protected readonly selectedSlots = signal<Slot[]>([]);
  protected readonly submitting = signal(false);
  /** Length of the booking being moved; a 2-hour booking needs 2 free hours in a row. */
  protected readonly rescheduleSlotCount = signal(1);

  protected readonly maxPick = computed(() => this.info()?.maxSlotsPerBooking ?? 1);
  protected readonly selectedDay = computed(() => this.days().find(d => d.date === this.selectedDate()) ?? null);
  protected readonly visibleSlots = computed(() => {
    const day = this.selectedDay();
    if (!day) return [];
    return this.reschedule() ? validStarts(day.slots, this.rescheduleSlotCount()) : day.slots;
  });
  protected readonly visibleDays = computed(() =>
    this.reschedule() ? this.days().filter(d => validStarts(d.slots, this.rescheduleSlotCount()).length > 0) : this.days());
  protected readonly selectionEnd = computed(() => {
    const picked = this.selectedSlots();
    if (picked.length === 0) return null;
    const last = picked[picked.length - 1];
    const [h, m] = last.localStart.split(':').map(Number);
    const endMinutes = h * 60 + m + (this.info()?.sessionMinutes ?? 60);
    return `${String(Math.floor(endMinutes / 60) % 24).padStart(2, '0')}:${String(endMinutes % 60).padStart(2, '0')}:00`;
  });
  protected readonly totalPrice = computed(() =>
    formatPrice((this.info()?.sessionPriceEgp ?? 0) * Math.max(this.selectedSlots().length, 1), this.locale));

  protected readonly form = inject(NonNullableFormBuilder).group({
    fullName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
    phone: ['', [Validators.required, egyptianMobileValidator]],
    note: ['', [Validators.maxLength(1000)]],
    consent: [false, [Validators.requiredTrue]],
  });

  protected readonly formatDay = (date: string) => formatDay(date, this.locale);
  protected readonly dayLabel = (date: string) => formatDayShort(date, this.locale);
  protected readonly formatTime = (time: string) => formatTime(time, this.locale);
  protected readonly isSelected = (slot: Slot) => this.selectedSlots().some(s => s.startUtc === slot.startUtc);

  constructor() {
    // Prefill from the account; the phone may be empty for Google sign-ups.
    const me = this.auth.me();
    if (me) this.form.patchValue({ fullName: me.fullName, phone: me.phone });

    // Reload whenever ?reschedule changes, since the same page instance can be reused.
    effect(() => {
      this.reschedule();
      untracked(() => {
        this.selectedSlots.set([]);
        this.loadSlots();
      });
    });
  }

  protected loadSlots(): void {
    this.loading.set(true);
    const today = todayInCairo();
    const token = this.reschedule();
    forkJoin({
      info: this.api.info(),
      slotCount: token ? this.api.getBooking(token).pipe(map(b => b.slotCount)) : of(1),
    }).pipe(
      tap(({ info, slotCount }) => {
        this.info.set(info);
        this.rescheduleSlotCount.set(slotCount);
      }),
      switchMap(({ info }) => this.api.slots(today, addDays(today, Math.min(info.maxDaysAhead, 60)))),
    ).subscribe({
      next: days => {
        this.days.set(days);
        const visible = this.visibleDays();
        if (!visible.some(d => d.date === this.selectedDate())) this.selectedDate.set(visible[0]?.date ?? null);
        this.loading.set(false);
      },
      error: err => {
        this.error.set(errorMessage(apiErrorCode(err)));
        this.loading.set(false);
      },
    });
  }

  protected pickDate(date: string): void {
    this.selectedDate.set(date);
    this.selectedSlots.set([]);
  }

  protected pickSlot(slot: Slot): void {
    this.error.set(null);
    const token = this.reschedule();
    if (token) {
      this.moveBooking(token, slot);
      return;
    }
    const wasEmpty = this.selectedSlots().length === 0;
    this.selectedSlots.update(picked => toggleSlot(picked, slot, this.maxPick()));
    if (wasEmpty) {
      // Let the form render, then bring it into view on phones.
      setTimeout(() => document.getElementById('details')?.scrollIntoView({ behavior: 'smooth', block: 'start' }));
    }
  }

  protected submit(): void {
    const picked = this.selectedSlots();
    if (picked.length === 0 || this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    this.submitting.set(true);
    this.error.set(null);
    this.api.createBooking({
      startUtc: picked[0].startUtc,
      slotCount: picked.length,
      fullName: v.fullName.trim(),
      phone: normalizePhone(v.phone),
      note: v.note.trim() || null,
      language: this.locale,
      consent: v.consent,
    }).subscribe({
      next: booking => this.router.navigate(['/booking', booking.manageToken], { queryParams: { new: 1 } }),
      error: err => this.handleError(err),
    });
  }

  private moveBooking(token: string, slot: Slot): void {
    this.submitting.set(true);
    this.api.rescheduleBooking(token, slot.startUtc).subscribe({
      next: booking => this.router.navigate(['/booking', booking.manageToken], { queryParams: { moved: 1 } }),
      error: err => this.handleError(err),
    });
  }

  private handleError(err: unknown): void {
    const code = apiErrorCode(err);
    if (code === 'unauthorized') {
      // Session ended (e.g. signed out in another tab): sign in again and come back here.
      this.auth.sessionExpired();
      this.router.navigate(['/login'], { queryParams: { returnUrl: this.router.url } });
      return;
    }
    this.error.set(errorMessage(code));
    this.submitting.set(false);
    if (code === 'slot_unavailable') {
      this.selectedSlots.set([]);
      this.loadSlots();
    }
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }
}
