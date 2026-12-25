import { Component, LOCALE_ID, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { apiErrorCode } from '../../core/api';
import { AuthService, safeReturnUrl } from '../../core/auth';
import { toAppLocale } from '../../core/locale';
import { errorMessage } from '../../core/messages';
import { egyptianMobileValidator, normalizePhone } from '../../core/phone';
import { GoogleButton } from './google-button';

/** Same rule as the server: at least 8 characters including a digit. */
export const PASSWORD_PATTERN = /^(?=.*\d).{8,}$/;

@Component({
  selector: 'app-register',
  imports: [ReactiveFormsModule, RouterLink, GoogleButton],
  template: `
    @if (sentTo(); as email) {
      <h1 i18n="@@registerCheckTitle">تحقق من بريدك</h1>
      <div class="card">
        <p i18n="@@registerCheckBody">أرسلنا رابط تأكيد إلى <strong class="ltr">{{ email }}</strong>. افتح الرابط لتفعيل حسابك ثم سجّل الدخول.</p>
        <p class="muted" i18n="@@registerCheckSpam">لم تجد الرسالة؟ تحقق من مجلد الرسائل غير المرغوب فيها (Spam).</p>
      </div>
      <div class="links"><a routerLink="/login" i18n="@@registerToLogin">الذهاب إلى تسجيل الدخول</a></div>
    } @else {
      <h1 i18n="@@registerTitle">إنشاء حساب</h1>
      <p class="muted" i18n="@@registerHint">أنشئ حسابًا لتحجز جلساتك وتتابعها بسهولة.</p>

      @if (error(); as message) {
        <div class="alert alert-error" role="alert">{{ message }}</div>
      }

      <form class="card" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <div class="field">
          <label for="fullName" i18n="@@fieldName">الاسم</label>
          <input id="fullName" formControlName="fullName" autocomplete="name" />
          @if (form.controls.fullName.touched && form.controls.fullName.invalid) {
            <span class="error" i18n="@@fieldNameError">من فضلك اكتب اسمك.</span>
          }
        </div>
        <div class="field">
          <label for="email" i18n="@@fieldEmailRequired">البريد الإلكتروني</label>
          <input id="email" class="ltr-input" formControlName="email" type="email" autocomplete="email" />
          @if (form.controls.email.touched && form.controls.email.invalid) {
            <span class="error" i18n="@@fieldEmailError">البريد الإلكتروني غير صحيح.</span>
          }
        </div>
        <div class="field">
          <label for="phone" i18n="@@fieldPhone">رقم الموبايل</label>
          <input id="phone" class="ltr-input" formControlName="phone" type="tel" inputmode="tel" autocomplete="tel" placeholder="01XXXXXXXXX" />
          @if (form.controls.phone.touched && form.controls.phone.invalid) {
            <span class="error" i18n="@@fieldPhoneError">اكتب رقم موبايل مصري صحيح مثل 01012345678.</span>
          }
        </div>
        <div class="field">
          <label for="password" i18n="@@fieldPassword">كلمة المرور</label>
          <input id="password" class="ltr-input" formControlName="password" type="password" autocomplete="new-password" />
          <span class="hint" i18n="@@fieldPasswordHint">8 أحرف على الأقل، منها رقم واحد على الأقل.</span>
          @if (form.controls.password.touched && form.controls.password.invalid) {
            <span class="error" i18n="@@errWeakPassword">كلمة المرور يجب أن تكون 8 أحرف على الأقل وتحتوي على رقم.</span>
          }
        </div>
        <button type="submit" class="btn btn-primary full" [disabled]="busy()" i18n="@@registerSubmit">إنشاء الحساب</button>
        <app-google-button (token)="google($event)" />
      </form>

      <div class="links">
        <span>
          <ng-container i18n="@@registerHaveAccount">لديك حساب بالفعل؟</ng-container>
          <a routerLink="/login" [queryParams]="{ returnUrl: returnUrl() }" i18n="@@registerLoginLink">سجّل الدخول</a>
        </span>
      </div>
    }
  `,
  styleUrl: './auth.scss',
})
export class Register {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly locale = toAppLocale(inject(LOCALE_ID));

  readonly returnUrl = input<string>();

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly sentTo = signal<string | null>(null);

  protected readonly form = inject(NonNullableFormBuilder).group({
    fullName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(200)]],
    phone: ['', [Validators.required, egyptianMobileValidator]],
    password: ['', [Validators.required, Validators.pattern(PASSWORD_PATTERN), Validators.maxLength(100)]],
  });

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.error.set(null);
    this.auth.register({
      fullName: v.fullName.trim(),
      email: v.email.trim(),
      phone: normalizePhone(v.phone),
      password: v.password,
      language: this.locale,
    }).subscribe({
      next: () => this.sentTo.set(v.email.trim()),
      error: err => this.fail(err),
    });
  }

  protected google(idToken: string): void {
    this.busy.set(true);
    this.auth.google(idToken).subscribe({
      next: () => this.router.navigateByUrl(safeReturnUrl(this.returnUrl())),
      error: err => this.fail(err),
    });
  }

  private fail(err: unknown): void {
    this.error.set(errorMessage(apiErrorCode(err)));
    this.busy.set(false);
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }
}
