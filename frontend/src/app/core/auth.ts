import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Observable, catchError, firstValueFrom, map, of, tap } from 'rxjs';

export interface Me {
  id: number;
  email: string;
  fullName: string;
  phone: string;
  language: 'ar' | 'en';
  roles: string[];
  hasPassword: boolean;
}

export interface RegisterRequest {
  fullName: string;
  email: string;
  phone: string;
  password: string;
  language: 'ar' | 'en';
}

/**
 * Who is signed in. The session lives in an httpOnly cookie, so the browser code never
 * sees a token; it only asks the API "who am I?".
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private loading?: Promise<Me | null>;

  /** undefined until the first check finishes, then the user or null. */
  readonly me = signal<Me | null | undefined>(undefined);
  readonly isAdmin = computed(() => this.me()?.roles.includes('Admin') ?? false);

  /** Checks the session once; later calls reuse the answer. */
  ensureLoaded(): Promise<Me | null> {
    this.loading ??= firstValueFrom(
      this.http.get<Me>('/api/auth/me').pipe(
        catchError(() => of(null)),
        tap(me => this.me.set(me)),
      ),
    );
    return this.loading;
  }

  login(email: string, password: string): Observable<Me> {
    return this.http.post<Me>('/api/auth/login', { email, password, remember: true }).pipe(tap(me => this.signedIn(me)));
  }

  google(idToken: string): Observable<Me> {
    return this.http.post<Me>('/api/auth/google', { idToken }).pipe(tap(me => this.signedIn(me)));
  }

  register(request: RegisterRequest): Observable<void> {
    return this.http.post<void>('/api/auth/register', request);
  }

  confirmEmail(userId: number, code: string): Observable<Me> {
    return this.http.post<Me>('/api/auth/confirm-email', { userId, code }).pipe(tap(me => this.signedIn(me)));
  }

  resendConfirmation(email: string, language: 'ar' | 'en'): Observable<void> {
    return this.http.post<void>('/api/auth/resend-confirmation', { email, language });
  }

  forgotPassword(email: string, language: 'ar' | 'en'): Observable<void> {
    return this.http.post<void>('/api/auth/forgot-password', { email, language });
  }

  resetPassword(userId: number, code: string, newPassword: string): Observable<void> {
    return this.http.post<void>('/api/auth/reset-password', { userId, code, newPassword });
  }

  updateProfile(fullName: string, phone: string, language: 'ar' | 'en'): Observable<Me> {
    return this.http.put<Me>('/api/auth/me/profile', { fullName, phone, language }).pipe(tap(me => this.me.set(me)));
  }

  logout(): Observable<void> {
    return this.http.post<void>('/api/auth/logout', null).pipe(
      catchError(() => of(undefined)),
      map(() => undefined),
      tap(() => this.signedIn(null)),
    );
  }

  /** Call when the API says the session is gone (401). */
  sessionExpired(): void {
    this.signedIn(null);
  }

  private signedIn(me: Me | null): void {
    this.me.set(me);
    this.loading = Promise.resolve(me);
  }
}

/** Only lets signed-in users through; others go to the login page and come back afterwards. */
export const authGuard: CanActivateFn = async (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  if (await auth.ensureLoaded()) return true;
  return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

/** Keeps signed-in users away from the login/register pages. */
export const guestGuard: CanActivateFn = async () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const me = await auth.ensureLoaded();
  if (!me) return true;
  return router.createUrlTree([me.roles.includes('Admin') ? '/admin' : '/my-bookings']);
};

/** Accepts only in-app paths, so a crafted link can't send people to another site after login. */
export function safeReturnUrl(url: string | null | undefined): string {
  return url && url.startsWith('/') && !url.startsWith('//') && !url.startsWith('/\\') ? url : '/my-bookings';
}

export function isUnauthorized(error: unknown): boolean {
  return error instanceof HttpErrorResponse && error.status === 401;
}
