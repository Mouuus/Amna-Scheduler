import { Component, LOCALE_ID, OnInit, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { debounceTime, distinctUntilChanged, switchMap, tap } from 'rxjs';
import { AdminApi, AdminClient } from '../../core/admin-api';
import { apiErrorCode } from '../../core/api';
import { toInternational, whatsAppLink } from '../../core/format';
import { toAppLocale } from '../../core/locale';
import { errorMessage } from '../../core/messages';

@Component({
  selector: 'app-admin-clients',
  imports: [ReactiveFormsModule],
  template: `
    <h1 i18n="@@adminClientsTitle">العملاء</h1>
    <div class="toolbar">
      <input type="search" class="search" [formControl]="search" i18n-placeholder="@@adminSearch"
             placeholder="ابحثي بالاسم أو الموبايل أو البريد" i18n-aria-label="@@adminSearch" aria-label="ابحثي بالاسم أو الموبايل أو البريد" />
    </div>

    @if (error(); as message) {
      <div class="alert alert-error" role="alert">{{ message }}</div>
    }

    @if (loading()) {
      <p class="muted" i18n="@@loading">جارٍ التحميل…</p>
    } @else if (clients().length === 0) {
      <div class="card empty"><p i18n="@@adminNoClients">لا يوجد عملاء.</p></div>
    } @else {
      <ul class="list">
        @for (c of clients(); track c.id) {
          <li class="card client">
            <div>
              <strong>{{ c.fullName }}</strong>
              <div class="contact">
                @if (c.phone) {
                  <a class="ltr" [href]="'tel:' + international(c.phone)">{{ c.phone }}</a>
                  · <a [href]="whatsApp(c.phone)" target="_blank" rel="noopener" i18n="@@adminWhatsApp">واتساب</a>
                }
                @if (c.email) {
                  @if (c.phone) { · }
                  <span class="ltr muted">{{ c.email }}</span>
                }
              </div>
              @if (c.lastSessionUtc) {
                <div class="muted small"><ng-container i18n="@@adminLastSession">آخر جلسة:</ng-container> {{ date(c.lastSessionUtc) }}</div>
              }
            </div>
            <div class="counts">
              <span class="badge badge-info" i18n="@@adminTotalSessions">{{ c.totalBookings }} جلسة</span>
              @if (c.upcomingBookings > 0) {
                <span class="badge badge-ok" i18n="@@adminUpcomingCount">{{ c.upcomingBookings }} قادمة</span>
              }
              @if (c.unpaidBookings > 0) {
                <span class="badge badge-wait" i18n="@@adminUnpaidCount">{{ c.unpaidBookings }} غير مدفوعة</span>
              }
            </div>
          </li>
        }
      </ul>
    }
  `,
  styleUrl: './admin.scss',
  styles: `
    .search { width: 100%; max-width: 420px; }
    .list { list-style: none; padding: 0; display: flex; flex-direction: column; gap: 8px; }
    .client { display: flex; justify-content: space-between; gap: 12px; flex-wrap: wrap; align-items: center; }
    .contact a { color: var(--brand); }
    .counts { display: flex; gap: 6px; flex-wrap: wrap; }
    .small { font-size: 0.85rem; }
  `,
})
export class AdminClients implements OnInit {
  private readonly api = inject(AdminApi);
  private readonly locale = toAppLocale(inject(LOCALE_ID));

  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly clients = signal<AdminClient[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  protected readonly international = toInternational;
  protected readonly whatsApp = (phone: string) => whatsAppLink(phone, '');
  private readonly dateFormat = new Intl.DateTimeFormat(this.locale === 'ar' ? 'ar-EG' : 'en-US', {
    dateStyle: 'medium',
    timeZone: 'Africa/Cairo',
  });
  protected readonly date = (utc: string) => this.dateFormat.format(new Date(utc));

  ngOnInit(): void {
    this.load('');
    this.search.valueChanges.pipe(
      debounceTime(300),
      distinctUntilChanged(),
      tap(() => this.loading.set(true)),
      switchMap(term => this.api.clients(term.trim())),
    ).subscribe({
      next: list => this.done(list),
      error: err => this.fail(err),
    });
  }

  private load(term: string): void {
    this.api.clients(term).subscribe({ next: list => this.done(list), error: err => this.fail(err) });
  }

  private done(list: AdminClient[]): void {
    this.clients.set(list);
    this.loading.set(false);
  }

  private fail(err: unknown): void {
    this.error.set(errorMessage(apiErrorCode(err)));
    this.loading.set(false);
  }
}
