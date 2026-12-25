import { Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { apiErrorCode } from '../../core/api';
import { AuthService } from '../../core/auth';
import { errorMessage } from '../../core/messages';
import { PASSWORD_PATTERN } from './register';

/** Landing page for the link in the reset email (?userId=…&code=…). */
@Component({
  selector: 'app-reset-password',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <h1 i18n="@@resetTitle">تعيين كلمة مرور جديدة</h1>
    @if (done()) {
      <div class="alert alert-success" role="status" i18n="@@resetDone">تم تغيير كلمة المرور. يمكنك الآن تسجيل الدخول.</div>
      <a class="btn btn-primary full" routerLink="/login" i18n="@@loginSubmit">دخول</a>
    } @else {
      @if (error(); as message) {
        <div class="alert alert-error" role="alert">{{ message }}</div>
      }
      <form class="card" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <div class="field">
          <label for="password" i18n="@@resetNewPassword">كلمة المرور الجديدة</label>
          <input id="password" class="ltr-input" formControlName="password" type="password" autocomplete="new-password" />
          <span class="hint" i18n="@@fieldPasswordHint">8 أحرف على الأقل، منها رقم واحد على الأقل.</span>
          @if (form.controls.password.touched && form.controls.password.invalid) {
            <span class="error" i18n="@@errWeakPassword">كلمة المرور يجب أن تكون 8 أحرف على الأقل وتحتوي على رقم.</span>
          }
        </div>
        <button type="submit" class="btn btn-primary full" [disabled]="busy()" i18n="@@resetSubmit">حفظ كلمة المرور</button>
      </form>
      <div class="links"><a routerLink="/forgot-password" i18n="@@resetRequestNew">طلب رابط جديد</a></div>
    }
  `,
  styleUrl: './auth.scss',
})
export class ResetPassword {
  private readonly auth = inject(AuthService);

  readonly userId = input<string>();
  readonly code = input<string>();

  protected readonly busy = signal(false);
  protected readonly done = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly form = inject(NonNullableFormBuilder).group({
    password: ['', [Validators.required, Validators.pattern(PASSWORD_PATTERN), Validators.maxLength(100)]],
  });

  protected submit(): void {
    const userId = Number(this.userId());
    const code = this.code();
    if (!userId || !code) {
      this.error.set(errorMessage('invalid_link'));
      return;
    }
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    this.auth.resetPassword(userId, code, this.form.controls.password.value).subscribe({
      next: () => this.done.set(true),
      error: err => {
        this.error.set(errorMessage(apiErrorCode(err)));
        this.busy.set(false);
      },
    });
  }
}
