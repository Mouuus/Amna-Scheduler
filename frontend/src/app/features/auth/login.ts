import { Component, LOCALE_ID, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { ApiErrorCode, apiErrorCode } from '../../core/api';
import { AuthService, Me, safeReturnUrl } from '../../core/auth';
import { toAppLocale } from '../../core/locale';
import { errorMessage } from '../../core/messages';
import { GoogleButton } from './google-button';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, RouterLink, GoogleButton],
  template: `
    <h1 i18n="@@loginTitle">تسجيل الدخول</h1>
    <p class="muted" i18n="@@loginHint">سجّل الدخول لحجز جلستك ومتابعة حجوزاتك.</p>

    @if (error(); as message) {
      <div class="alert alert-error" role="alert">
        {{ message }}
        @if (errorCode() === 'email_not_confirmed') {
          <br />
          <button type="button" class="link-button" (click)="resend()" i18n="@@loginResend">إعادة إرسال رابط التأكيد</button>
        }
      </div>
    }
    @if (resent()) {
      <div class="alert alert-success" role="status" i18n="@@loginResent">أرسلنا رابط التأكيد مرة أخرى. تحقق من بريدك.</div>
    }

    <form class="card" [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <div class="field">
        <label for="email" i18n="@@fieldEmailRequired">البريد الإلكتروني</label>
        <input id="email" class="ltr-input" formControlName="email" type="email" autocomplete="email" />
        @if (form.controls.email.touched && form.controls.email.invalid) {
          <span class="error" i18n="@@fieldEmailError">البريد الإلكتروني غير صحيح.</span>
        }
      </div>
      <div class="field">
        <label for="password" i18n="@@fieldPassword">كلمة المرور</label>
        <input id="password" class="ltr-input" formControlName="password" type="password" autocomplete="current-password" />
        @if (form.controls.password.touched && form.controls.password.invalid) {
          <span class="error" i18n="@@fieldPasswordRequired">اكتب كلمة المرور.</span>
        }
      </div>
      <button type="submit" class="btn btn-primary full" [disabled]="busy()" i18n="@@loginSubmit">دخول</button>
      <app-google-button (token)="google($event)" />
    </form>

    <div class="links">
      <a routerLink="/forgot-password" i18n="@@loginForgot">نسيت كلمة المرور؟</a>
      <span>
        <ng-container i18n="@@loginNoAccount">ليس لديك حساب؟</ng-container>
        <a routerLink="/register" [queryParams]="{ returnUrl: returnUrl() }" i18n="@@loginRegisterLink">أنشئ حسابًا</a>
      </span>
    </div>
  `,
  styleUrl: './auth.scss',
})
export class Login {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly locale = toAppLocale(inject(LOCALE_ID));

  /** Where to go after signing in (?returnUrl=…). */
  readonly returnUrl = input<string>();

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorCode = signal<ApiErrorCode | null>(null);
  protected readonly resent = signal(false);

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required]],
  });

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const { email, password } = this.form.getRawValue();
    this.run(this.auth.login(email.trim(), password));
  }

  protected google(idToken: string): void {
    this.run(this.auth.google(idToken));
  }

  protected resend(): void {
    this.auth.resendConfirmation(this.form.controls.email.value.trim(), this.locale).subscribe(() => {
      this.error.set(null);
      this.resent.set(true);
    });
  }

  private run(request: Observable<Me>): void {
    this.busy.set(true);
    this.error.set(null);
    this.resent.set(false);
    request.subscribe({
      next: me => this.router.navigateByUrl(me.roles.includes('Admin') && !this.returnUrl() ? '/admin' : safeReturnUrl(this.returnUrl())),
      error: err => {
        const code = apiErrorCode(err);
        this.errorCode.set(code);
        this.error.set(errorMessage(code));
        this.busy.set(false);
      },
    });
  }
}
