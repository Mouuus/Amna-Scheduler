import { Component, LOCALE_ID, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { apiErrorCode } from '../../core/api';
import { AuthService } from '../../core/auth';
import { toAppLocale } from '../../core/locale';
import { errorMessage } from '../../core/messages';

@Component({
  selector: 'app-forgot-password',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <h1 i18n="@@forgotTitle">استعادة كلمة المرور</h1>
    @if (sent()) {
      <div class="alert alert-success" role="status" i18n="@@forgotSent">إذا كان هذا البريد مسجلًا لدينا فستصلك رسالة بها رابط لتعيين كلمة مرور جديدة.</div>
    } @else {
      <p class="muted" i18n="@@forgotHint">اكتب بريدك الإلكتروني وسنرسل لك رابطًا لتعيين كلمة مرور جديدة.</p>
      @if (error(); as message) {
        <div class="alert alert-error" role="alert">{{ message }}</div>
      }
      <form class="card" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <div class="field">
          <label for="email" i18n="@@fieldEmailRequired">البريد الإلكتروني</label>
          <input id="email" class="ltr-input" formControlName="email" type="email" autocomplete="email" />
          @if (form.controls.email.touched && form.controls.email.invalid) {
            <span class="error" i18n="@@fieldEmailError">البريد الإلكتروني غير صحيح.</span>
          }
        </div>
        <button type="submit" class="btn btn-primary full" [disabled]="busy()" i18n="@@forgotSubmit">إرسال الرابط</button>
      </form>
    }
    <div class="links"><a routerLink="/login" i18n="@@registerToLogin">الذهاب إلى تسجيل الدخول</a></div>
  `,
  styleUrl: './auth.scss',
})
export class ForgotPassword {
  private readonly auth = inject(AuthService);
  private readonly locale = toAppLocale(inject(LOCALE_ID));

  protected readonly busy = signal(false);
  protected readonly sent = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
  });

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.busy.set(true);
    this.auth.forgotPassword(this.form.controls.email.value.trim(), this.locale).subscribe({
      next: () => this.sent.set(true),
      error: err => {
        this.error.set(errorMessage(apiErrorCode(err)));
        this.busy.set(false);
      },
    });
  }
}
