import { NgTemplateOutlet } from '@angular/common';
import { Component, LOCALE_ID, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, Booking, apiErrorCode } from '../../core/api';
import { AuthService } from '../../core/auth';
import { formatDay, formatTime } from '../../core/format';
import { toAppLocale } from '../../core/locale';
import { errorMessage } from '../../core/messages';

@Component({
  selector: 'app-my-bookings',
  imports: [RouterLink, NgTemplateOutlet],
  template: `
    <div class="head">
      <div>
        <h1 i18n="@@myTitle">حجوزاتي</h1>
        @if (auth.me(); as me) {
          <p class="muted" i18n="@@myGreeting">أهلًا {{ me.fullName }}</p>
        }
      </div>
      <a class="btn btn-primary" routerLink="/book" i18n="@@homeCta">احجز جلسة</a>
    </div>

    @if (error(); as message) {
      <div class="alert alert-error" role="alert">{{ message }}</div>
    }

    @if (loading()) {
      <p class="muted" i18n="@@loading">جارٍ التحميل…</p>
    } @else if (bookings().length === 0) {
      <div class="card empty"><p i18n="@@myEmpty">لا توجد لديك حجوزات بعد.</p></div>
    } @else {
      @if (upcoming().length > 0) {
        <h2 i18n="@@myUpcoming">القادمة</h2>
        <ul class="list">
          @for (b of upcoming(); track b.manageToken) {
            <ng-container *ngTemplateOutlet="row; context: { $implicit: b }" />
          }
        </ul>
      }
      @if (past().length > 0) {
        <h2 i18n="@@myPast">السابقة والملغاة</h2>
        <ul class="list past">
          @for (b of past(); track b.manageToken) {
            <ng-container *ngTemplateOutlet="row; context: { $implicit: b }" />
          }
        </ul>
      }
    }

    <ng-template #row let-b>
      <li>
        <a class="card item" [routerLink]="['/booking', b.manageToken]">
          <span class="when">{{ when(b) }}</span>
          <span class="tags">
            @switch (b.status) {
              @case ('Confirmed') { <span class="badge badge-ok" i18n="@@statusConfirmed">مؤكد</span> }
              @case ('Cancelled') { <span class="badge badge-off" i18n="@@statusCancelled">ملغي</span> }
              @case ('Completed') { <span class="badge badge-ok" i18n="@@statusCompleted">تمت</span> }
              @case ('NoShow') { <span class="badge badge-off" i18n="@@statusNoShow">لم يتم الاتصال</span> }
            }
            @if (b.status !== 'Cancelled') {
              @if (b.paymentStatus === 'Paid') {
                <span class="badge badge-ok" i18n="@@payPaid">مدفوع</span>
              } @else if (b.paymentStatus === 'Unpaid') {
                <span class="badge badge-wait" i18n="@@payUnpaid">بانتظار الدفع</span>
              }
            }
          </span>
        </a>
      </li>
    </ng-template>
  `,
  styles: `
    .head { display: flex; align-items: center; justify-content: space-between; gap: 12px; flex-wrap: wrap; }
    .list { list-style: none; padding: 0; margin: 0 0 24px; display: flex; flex-direction: column; gap: 10px; }
    .item { display: flex; align-items: center; justify-content: space-between; gap: 12px; flex-wrap: wrap;
      color: inherit; text-decoration: none; }
    .item:hover { border-color: var(--brand); }
    .when { font-weight: 600; }
    .tags { display: flex; gap: 6px; flex-wrap: wrap; }
    .past .item { opacity: 0.75; }
    .badge { display: inline-block; padding: 2px 12px; border-radius: 999px; font-size: 0.85rem; font-weight: 600; }
    .badge-ok { background: var(--success-soft); color: var(--success); }
    .badge-off { background: var(--danger-soft); color: var(--danger); }
    .badge-wait { background: var(--warn-soft); }
    .empty { text-align: center; }
  `,
})
export class MyBookings implements OnInit {
  private readonly api = inject(Api);
  private readonly locale = toAppLocale(inject(LOCALE_ID));
  protected readonly auth = inject(AuthService);

  protected readonly bookings = signal<Booking[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  // The API returns upcoming bookings first (soonest first), then the rest.
  protected readonly upcoming = computed(() =>
    this.bookings().filter(b => b.status === 'Confirmed' && new Date(b.endUtc).getTime() > Date.now()));
  protected readonly past = computed(() => this.bookings().filter(b => !this.upcoming().includes(b)));

  protected readonly when = (b: Booking) =>
    `${formatDay(b.localDate, this.locale)} · ${formatTime(b.localStart, this.locale)} – ${formatTime(b.localEnd, this.locale)}`;

  ngOnInit(): void {
    this.api.myBookings().subscribe({
      next: list => {
        this.bookings.set(list);
        this.loading.set(false);
      },
      error: err => {
        this.error.set(errorMessage(apiErrorCode(err)));
        this.loading.set(false);
      },
    });
  }
}
