import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Observable } from 'rxjs';
import { BookingStatus, PaymentStatus } from './api';
import { AuthService } from './auth';

export interface AdminBooking {
  id: number;
  manageToken: string;
  startUtc: string;
  endUtc: string;
  localDate: string;
  localStart: string;
  localEnd: string;
  slotCount: number;
  status: BookingStatus;
  paymentStatus: PaymentStatus;
  paymentReference: string | null;
  paidAt: string | null;
  priceEgp: number;
  clientId: number;
  clientName: string;
  phone: string;
  email: string | null;
  clientNote: string | null;
  adminNote: string | null;
  language: 'ar' | 'en';
  createdAt: string;
  cancelledAt: string | null;
}

export interface AdminSummary {
  today: number;
  next7Days: number;
  unpaidCount: number;
  unpaidTotalEgp: number;
}

export type Weekday = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday';

export interface WeeklyRule {
  dayOfWeek: Weekday;
  startTime: string; // HH:mm:ss
  endTime: string; // HH:mm:ss, 00:00:00 = midnight
}

export type OverrideType = 'Blocked' | 'Extra';

export interface AvailabilityOverride {
  id: number;
  date: string;
  type: OverrideType;
  startTime: string | null;
  endTime: string | null;
  note: string | null;
}

export interface Availability {
  weekly: WeeklyRule[];
  overrides: AvailabilityOverride[];
}

export interface CreateOverride {
  date: string;
  type: OverrideType;
  startTime: string | null;
  endTime: string | null;
  note: string | null;
}

export interface AdminSettings {
  sessionMinutes: number;
  startIntervalMinutes: number;
  bufferMinutes: number;
  minNoticeHours: number;
  maxDaysAhead: number;
  cancellationCutoffHours: number;
  reminderHoursBefore: number;
  maxUpcomingSlotsPerClient: number;
  sessionPriceEgp: number;
  vodafoneCashNumber: string;
  callNumber: string;
  whatsAppNumber: string;
  timeZone: string;
}

export interface AdminClient {
  id: number;
  fullName: string;
  phone: string;
  email: string | null;
  hasAccount: boolean;
  totalBookings: number;
  upcomingBookings: number;
  unpaidBookings: number;
  lastSessionUtc: string | null;
  createdAt: string;
}

/** The coach's portal API. Every call needs the Admin role. */
@Injectable({ providedIn: 'root' })
export class AdminApi {
  private readonly http = inject(HttpClient);

  summary(): Observable<AdminSummary> {
    return this.http.get<AdminSummary>('/api/admin/summary');
  }

  bookings(from: string, to: string): Observable<AdminBooking[]> {
    return this.http.get<AdminBooking[]>('/api/admin/bookings', { params: { from, to } });
  }

  setStatus(id: number, status: BookingStatus): Observable<AdminBooking> {
    return this.http.post<AdminBooking>(`/api/admin/bookings/${id}/status`, { status });
  }

  setPayment(id: number, status: PaymentStatus): Observable<AdminBooking> {
    return this.http.post<AdminBooking>(`/api/admin/bookings/${id}/payment`, { status });
  }

  setNote(id: number, note: string): Observable<AdminBooking> {
    return this.http.put<AdminBooking>(`/api/admin/bookings/${id}/note`, { note });
  }

  availability(): Observable<Availability> {
    return this.http.get<Availability>('/api/admin/availability');
  }

  saveWeekly(rules: WeeklyRule[]): Observable<Availability> {
    return this.http.put<Availability>('/api/admin/availability/weekly', rules);
  }

  addOverride(request: CreateOverride): Observable<AvailabilityOverride> {
    return this.http.post<AvailabilityOverride>('/api/admin/availability/overrides', request);
  }

  deleteOverride(id: number): Observable<void> {
    return this.http.delete<void>(`/api/admin/availability/overrides/${id}`);
  }

  settings(): Observable<AdminSettings> {
    return this.http.get<AdminSettings>('/api/admin/settings');
  }

  saveSettings(settings: AdminSettings): Observable<AdminSettings> {
    return this.http.put<AdminSettings>('/api/admin/settings', settings);
  }

  clients(search: string): Observable<AdminClient[]> {
    return this.http.get<AdminClient[]>('/api/admin/clients', { params: search ? { search } : {} });
  }
}

/** Only the coach's account gets into /admin; clients go to their bookings, guests to login. */
export const adminGuard: CanActivateFn = async (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const me = await auth.ensureLoaded();
  if (!me) return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
  return me.roles.includes('Admin') ? true : router.createUrlTree(['/my-bookings']);
};

/** "HH:mm" from an <input type="time"> to the API's "HH:mm:ss". */
export function toApiTime(value: string): string {
  return value.length === 5 ? `${value}:00` : value;
}

/** "HH:mm:ss" from the API to "HH:mm" for an <input type="time">. */
export function toInputTime(value: string | null): string {
  return value ? value.slice(0, 5) : '';
}

/** Minutes since midnight; an end of 00:00 means midnight (24:00). */
export function minutesOf(time: string, isEnd = false): number {
  const [h, m] = time.split(':').map(Number);
  const minutes = h * 60 + m;
  return isEnd && minutes === 0 ? 24 * 60 : minutes;
}

/** Same rules as the server: each range ends after it starts, and ranges on one day don't overlap. */
export function weeklyProblems(rules: WeeklyRule[]): 'order' | 'overlap' | null {
  if (rules.some(r => minutesOf(r.endTime, true) <= minutesOf(r.startTime))) return 'order';
  const byDay = new Map<Weekday, WeeklyRule[]>();
  for (const r of rules) byDay.set(r.dayOfWeek, [...(byDay.get(r.dayOfWeek) ?? []), r]);
  for (const day of byDay.values()) {
    const sorted = [...day].sort((a, b) => minutesOf(a.startTime) - minutesOf(b.startTime));
    for (let i = 1; i < sorted.length; i++) {
      if (minutesOf(sorted[i - 1].endTime, true) > minutesOf(sorted[i].startTime)) return 'overlap';
    }
  }
  return null;
}
