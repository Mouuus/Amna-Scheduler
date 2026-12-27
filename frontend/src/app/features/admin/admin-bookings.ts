import { DOCUMENT } from '@angular/common';
import { Component, LOCALE_ID, OnInit, computed, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AdminApi, AdminBooking, AdminSummary } from '../../core/admin-api';
import { BookingStatus, PaymentStatus, apiErrorCode } from '../../core/api';
import { addDays, formatDay, formatPrice, formatTime, todayInCairo, toInternational, whatsAppLink } from '../../core/format';
import { toAppLocale } from '../../core/locale';
import { errorMessage } from '../../core/messages';

interface DayGroup {
  date: string;
  bookings: AdminBooking[];
}

@Component({
  selector: 'app-admin-bookings',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    @if (summary(); as s) {
      <section class="stats">
        <div class="card stat"><span class="value">{{ s.today }}</span><span class="label" i18n="@@adminStatToday">جلسات اليوم</span></div>
        <div class="card stat"><span class="value">{{ s.next7Days }}</span><span class="label" i18n="@@adminStatWeek">خلال ٧ أيام</span></div>
        <div class="card stat" [class.warn]="s.unpaidCount > 0">
          <span class="value">{{ s.unpaidCount }}</span>
          <span class="label" i18n="@@adminStatUnpaid">غير مدفوعة ({{ price(s.unpaidTotalEgp) }} جنيه)</span>
        </div>
      </section>
    }

    <div class="toolbar">
      <button type="button" class="btn btn-sm" (click)="shift(-7)" i18n="@@adminPrevWeek">الأسبوع السابق</button>
      <button type="button" class="btn btn-sm" (click)="goToday()" i18n="@@adminThisWeek">من اليوم</button>
      <button type="button" class="btn btn-sm" (click)="shift(7)" i18n="@@adminNextWeek">الأسبوع التالي</button>
      <input type="date" [value]="from()" (change)="pickDate($any($event.target).value)" i18n-aria-label="@@adminPickDate" aria-label="اختر تاريخ البداية" />
      <label class="toggle">
        <input type="checkbox" [checked]="showCancelled()" (change)="showCancelled.set($any($event.target).checked)" />
        <span i18n="@@adminShowCancelled">إظهار الملغاة</span>
      </label>
    </div>
    <p class="muted range">{{ formatDay(from()) }} – {{ formatDay(to()) }}</p>

    @if (error(); as message) {
      <div class="alert alert-error" role="alert">{{ message }}</div>
    }

    @if (loading()) {
      <p class="muted" i18n="@@loading">جارٍ التحميل…</p>
    } @else if (groups().length === 0) {
      <div class="card empty"><p i18n="@@adminNoBookings">لا توجد حجوزات في هذه الفترة.</p></div>
    } @else {
      @for (group of groups(); track group.date) {
        <h2>{{ formatDay(group.date) }}</h2>
        <div class="list">
          @for (b of group.bookings; track b.id) {
            <article class="card booking" [class.cancelled]="b.status === 'Cancelled'">
              <header class="top">
                <strong class="time">{{ formatTime(b.localStart) }} – {{ formatTime(b.localEnd) }}</strong>
                <span class="badges">
                  @switch (b.status) {
                    @case ('Confirmed') { <span class="badge badge-info" i18n="@@statusConfirmed">مؤكد</span> }
                    @case ('Cancelled') { <span class="badge badge-off" i18n="@@statusCancelled">ملغي</span> }
                    @case ('Completed') { <span class="badge badge-ok" i18n="@@statusCompleted">تمت</span> }
                    @case ('NoShow') { <span class="badge badge-off" i18n="@@statusNoShow">لم يتم الاتصال</span> }
                  }
                  @switch (b.paymentStatus) {
                    @case ('Paid') { <span class="badge badge-ok" i18n="@@payPaid">مدفوع</span> }
                    @case ('Unpaid') { <span class="badge badge-wait" i18n="@@payUnpaid">بانتظار الدفع</span> }
                    @case ('Refunded') { <span class="badge badge-off" i18n="@@payRefunded">مسترد</span> }
                  }
                </span>
              </header>

              <p class="client">
                <strong>{{ b.clientName }}</strong>
                · <a class="ltr" [href]="'tel:' + international(b.phone)">{{ b.phone }}</a>
                · <a [href]="whatsApp(b)" target="_blank" rel="noopener" i18n="@@adminWhatsApp">واتساب</a>
                @if (b.email) { · <span class="ltr muted">{{ b.email }}</span> }
              </p>
              <p class="muted small">
                <ng-container i18n="@@adminPriceLine">المبلغ: {{ price(b.priceEgp) }} جنيه</ng-container>
                @if (b.paymentReference) {
                  · <ng-container i18n="@@adminReference">مرجع التحويل:</ng-container> <span class="ltr">{{ b.paymentReference }}</span>
                }
              </p>
              @if (b.clientNote) {
                <p class="note"><span class="muted" i18n="@@adminClientNote">ملاحظة العميل:</span> {{ b.clientNote }}</p>
              }

              @if (editingNote() === b.id) {
                <form class="note-form" [formGroup]="noteForm" (ngSubmit)="saveNote(b)">
                  <label [for]="'note-' + b.id" i18n="@@adminPrivateNote">ملاحظة خاصة (لا يراها العميل)</label>
                  <textarea [id]="'note-' + b.id" rows="3" [formControl]="noteControl"></textarea>
                  <span class="actions">
                    <button type="submit" class="btn btn-primary btn-sm" [disabled]="busy() === b.id" i18n="@@adminSave">حفظ</button>
                    <button type="button" class="btn btn-sm" (click)="editingNote.set(null)" i18n="@@adminCancelEdit">إلغاء</button>
                  </span>
                </form>
              } @else if (b.adminNote) {
                <p class="note private"><span class="muted" i18n="@@adminPrivateNoteShort">ملاحظتي:</span> {{ b.adminNote }}</p>
              }

              <div class="actions">
                @if (b.status !== 'Cancelled') {
                  @if (b.paymentStatus === 'Paid') {
                    <button type="button" class="btn btn-sm" [disabled]="busy() === b.id" (click)="setPayment(b, 'Unpaid')" i18n="@@adminMarkUnpaid">إلغاء تسجيل الدفع</button>
                  } @else {
                    <button type="button" class="btn btn-primary btn-sm" [disabled]="busy() === b.id" (click)="setPayment(b, 'Paid')" i18n="@@adminMarkPaid">تم الدفع</button>
                  }
                }
                @if (b.status === 'Confirmed' && started(b)) {
                  <button type="button" class="btn btn-sm" [disabled]="busy() === b.id" (click)="setStatus(b, 'Completed')" i18n="@@adminMarkDone">تمت الجلسة</button>
                  <button type="button" class="btn btn-sm" [disabled]="busy() === b.id" (click)="setStatus(b, 'NoShow')" i18n="@@adminMarkNoShow">لم يتصل</button>
                }
                @if (b.status === 'Completed' || b.status === 'NoShow') {
                  <button type="button" class="btn btn-sm" [disabled]="busy() === b.id" (click)="setStatus(b, 'Confirmed')" i18n="@@adminUndo">تراجع</button>
                }
                @if (editingNote() !== b.id) {
                  <button type="button" class="btn btn-sm" (click)="editNote(b)" i18n="@@adminEditNote">ملاحظة</button>
                }
                @if (b.status === 'Confirmed' && !started(b)) {
                  <a class="btn btn-sm" routerLink="/book" [queryParams]="{ reschedule: b.manageToken }" i18n="@@manageReschedule">تغيير الموعد</a>
                  <button type="button" class="btn btn-danger btn-sm" [disabled]="busy() === b.id" (click)="cancel(b)" i18n="@@manageCancel">إلغاء الحجز</button>
                }
                @if (b.status === 'Cancelled' && !started(b)) {
                  <button type="button" class="btn btn-sm" [disabled]="busy() === b.id" (click)="setStatus(b, 'Confirmed')" i18n="@@adminRestore">استعادة الحجز</button>
                }
              </div>
            </article>
          }
        </div>
      }
    }
  `,
  styleUrl: './admin.scss',
  styles: `
    .stats { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 10px; margin-bottom: 18px; }
    .stat { display: flex; flex-direction: column; gap: 2px; }
    .stat .value { font-size: 1.6rem; font-weight: 700; color: var(--brand); }
    .stat .label { color: var(--muted); font-size: 0.9rem; }
    .stat.warn .value { color: var(--danger); }
    .toggle { display: inline-flex; align-items: center; gap: 6px; }
    .range { margin: 0 0 8px; }
    .list { display: flex; flex-direction: column; gap: 10px; }
    .booking.cancelled { opacity: 0.6; }
    .top { display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap; }
    .time { font-size: 1.05rem; }
    .badges { display: flex; gap: 6px; flex-wrap: wrap; }
    .client { margin: 8px 0 2px; }
    .client a { color: var(--brand); }
    .small { font-size: 0.9rem; margin: 0; }
    .note { margin: 8px 0 0; padding: 8px 10px; background: var(--bg); border-radius: 8px; white-space: pre-wrap; }
    .note.private { background: var(--brand-soft); }
    .note-form { display: flex; flex-direction: column; gap: 6px; margin-top: 10px; }
    .note-form textarea { font: inherit; padding: 8px 10px; border: 1px solid var(--border); border-radius: 8px; }
    .actions { display: flex; gap: 6px; flex-wrap: wrap; margin-top: 10px; }
  `,
})
export class AdminBookings implements OnInit {
  private readonly api = inject(AdminApi);
  private readonly document = inject(DOCUMENT);
  private readonly locale = toAppLocale(inject(LOCALE_ID));

  protected readonly from = signal(todayInCairo());
  protected readonly to = computed(() => addDays(this.from(), 6));
  protected readonly bookings = signal<AdminBooking[]>([]);
  protected readonly summary = signal<AdminSummary | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal<number | null>(null);
  protected readonly showCancelled = signal(false);
  protected readonly editingNote = signal<number | null>(null);
  protected readonly noteControl = new FormControl('', { nonNullable: true, validators: [Validators.maxLength(2000)] });
  // A form directive is needed so Enter/submit is handled here instead of reloading the page.
  protected readonly noteForm = new FormGroup({ note: this.noteControl });

  protected readonly groups = computed<DayGroup[]>(() => {
    const visible = this.bookings().filter(b => this.showCancelled() || b.status !== 'Cancelled');
    const map = new Map<string, AdminBooking[]>();
    for (const b of visible) map.set(b.localDate, [...(map.get(b.localDate) ?? []), b]);
    return [...map.entries()].map(([date, bookings]) => ({ date, bookings }));
  });

  protected readonly formatDay = (date: string) => formatDay(date, this.locale);
  protected readonly formatTime = (time: string) => formatTime(time, this.locale);
  protected readonly price = (amount: number) => formatPrice(amount, this.locale);
  protected readonly international = toInternational;
  protected readonly started = (b: AdminBooking) => new Date(b.startUtc).getTime() <= Date.now();
  protected readonly whatsApp = (b: AdminBooking) =>
    whatsAppLink(b.phone, $localize`:@@adminWhatsAppText:مرحبًا ${b.clientName}:NAME:، بخصوص جلستك يوم ${this.formatDay(b.localDate)}:DATE: الساعة ${this.formatTime(b.localStart)}:TIME:`);

  ngOnInit(): void {
    this.load();
  }

  protected shift(days: number): void {
    this.from.update(d => addDays(d, days));
    this.load();
  }

  protected goToday(): void {
    this.from.set(todayInCairo());
    this.load();
  }

  protected pickDate(date: string): void {
    if (!date) return;
    this.from.set(date);
    this.load();
  }

  protected setPayment(b: AdminBooking, status: PaymentStatus): void {
    this.update(b, this.api.setPayment(b.id, status));
  }

  protected setStatus(b: AdminBooking, status: BookingStatus): void {
    this.update(b, this.api.setStatus(b.id, status));
  }

  protected cancel(b: AdminBooking): void {
    const ok = this.document.defaultView?.confirm(
      $localize`:@@adminCancelConfirm:إلغاء حجز ${b.clientName}:NAME:؟ سيصبح الموعد متاحًا لغيره. يُفضّل إبلاغ العميل.`);
    if (ok) this.setStatus(b, 'Cancelled');
  }

  protected editNote(b: AdminBooking): void {
    this.noteControl.setValue(b.adminNote ?? '');
    this.editingNote.set(b.id);
  }

  protected saveNote(b: AdminBooking): void {
    if (this.noteControl.invalid) return;
    this.update(b, this.api.setNote(b.id, this.noteControl.value), () => this.editingNote.set(null));
  }

  private update(b: AdminBooking, request: Observable<AdminBooking>, done?: () => void): void {
    this.busy.set(b.id);
    this.error.set(null);
    request.subscribe({
      next: updated => {
        this.bookings.update(list => list.map(x => (x.id === updated.id ? updated : x)));
        this.busy.set(null);
        done?.();
        this.loadSummary();
      },
      error: err => {
        this.error.set(errorMessage(apiErrorCode(err)));
        this.busy.set(null);
        window.scrollTo({ top: 0, behavior: 'smooth' });
      },
    });
  }

  private load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.bookings(this.from(), this.to()).subscribe({
      next: list => {
        this.bookings.set(list);
        this.loading.set(false);
      },
      error: err => {
        this.error.set(errorMessage(apiErrorCode(err)));
        this.loading.set(false);
      },
    });
    this.loadSummary();
  }

  private loadSummary(): void {
    this.api.summary().subscribe({ next: s => this.summary.set(s), error: () => {} });
  }
}
