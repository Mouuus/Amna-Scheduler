import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

/** Tabs for the coach's portal. */
@Component({
  selector: 'app-admin-layout',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <nav class="tabs" i18n-aria-label="@@adminNav" aria-label="لوحة التحكم">
      <a routerLink="bookings" routerLinkActive="active" i18n="@@adminTabBookings">الحجوزات</a>
      <a routerLink="availability" routerLinkActive="active" i18n="@@adminTabAvailability">المواعيد المتاحة</a>
      <a routerLink="clients" routerLinkActive="active" i18n="@@adminTabClients">العملاء</a>
      <a routerLink="settings" routerLinkActive="active" i18n="@@adminTabSettings">الإعدادات</a>
    </nav>
    <router-outlet />
  `,
  styles: `
    .tabs {
      display: flex;
      gap: 4px;
      overflow-x: auto;
      margin: -8px 0 20px;
      border-bottom: 1px solid var(--border);
    }
    .tabs a {
      padding: 10px 14px;
      color: var(--muted);
      text-decoration: none;
      font-weight: 600;
      white-space: nowrap;
      border-bottom: 3px solid transparent;
    }
    .tabs a.active {
      color: var(--brand);
      border-bottom-color: var(--brand);
    }
  `,
})
export class AdminLayout {}
