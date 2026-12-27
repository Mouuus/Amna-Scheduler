import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

export interface PublicInfo {
  sessionMinutes: number;
  sessionPriceEgp: number;
  vodafoneCashNumber: string;
  callNumber: string;
  whatsAppNumber: string;
  cancellationCutoffHours: number;
  maxDaysAhead: number;
  maxUpcomingSlotsPerClient: number;
  maxSlotsPerBooking: number;
  timeZone: string;
  /** Null when Google sign-in isn't set up. */
  googleClientId: string | null;
}

export interface Slot {
  localStart: string; // HH:mm:ss, Cairo time
  startUtc: string;
  endUtc: string;
}

export interface SlotDay {
  date: string; // yyyy-MM-dd, Cairo date
  slots: Slot[];
}

export type BookingStatus = 'Confirmed' | 'Cancelled' | 'Completed' | 'NoShow';
export type PaymentStatus = 'Unpaid' | 'Paid' | 'Refunded';

export interface Booking {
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
  fullName: string;
  phone: string;
  language: 'ar' | 'en';
  canCancel: boolean;
  /** Total for all slots in the booking. */
  priceEgp: number;
  callNumber: string;
  vodafoneCashNumber: string;
  whatsAppNumber: string;
}

export interface CreateBookingRequest {
  startUtc: string;
  fullName: string;
  phone: string;
  note: string | null;
  language: 'ar' | 'en';
  consent: boolean;
  slotCount: number;
}

/** Error codes the API returns in problem details (`code`), plus local fallbacks. */
export type ApiErrorCode =
  | 'slot_unavailable'
  | 'change_window_closed'
  | 'not_active'
  | 'limit_reached'
  | 'not_found'
  | 'not_started'
  | 'unauthorized'
  | 'forbidden'
  | 'email_taken'
  | 'weak_password'
  | 'invalid_credentials'
  | 'locked_out'
  | 'email_not_confirmed'
  | 'invalid_google_token'
  | 'invalid_link'
  | 'validation'
  | 'rate_limited'
  | 'network';

export function apiErrorCode(error: unknown): ApiErrorCode {
  if (!(error instanceof HttpErrorResponse)) return 'network';
  if (error.status === 0) return 'network';
  if (error.status === 429) return 'rate_limited';
  const code = error.error?.code;
  if (typeof code === 'string') return code as ApiErrorCode;
  if (error.status === 401) return 'unauthorized';
  if (error.status === 403) return 'forbidden';
  if (error.status === 400) return 'validation';
  if (error.status === 404) return 'not_found';
  return 'network';
}

@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);

  info(): Observable<PublicInfo> {
    return this.http.get<PublicInfo>('/api/public/info');
  }

  slots(from: string, to: string): Observable<SlotDay[]> {
    return this.http.get<SlotDay[]>('/api/slots', { params: { from, to } });
  }

  createBooking(request: CreateBookingRequest): Observable<Booking> {
    return this.http.post<Booking>('/api/bookings', request);
  }

  myBookings(): Observable<Booking[]> {
    return this.http.get<Booking[]>('/api/bookings/mine');
  }

  getBooking(token: string): Observable<Booking> {
    return this.http.get<Booking>(`/api/bookings/manage/${encodeURIComponent(token)}`);
  }

  cancelBooking(token: string): Observable<Booking> {
    return this.http.post<Booking>(`/api/bookings/manage/${encodeURIComponent(token)}/cancel`, null);
  }

  rescheduleBooking(token: string, startUtc: string): Observable<Booking> {
    return this.http.post<Booking>(`/api/bookings/manage/${encodeURIComponent(token)}/reschedule`, { startUtc });
  }

  setPaymentReference(token: string, reference: string): Observable<Booking> {
    return this.http.post<Booking>(`/api/bookings/manage/${encodeURIComponent(token)}/payment-reference`, { reference });
  }
}
