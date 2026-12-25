import { Component, OnInit, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { apiErrorCode } from '../../core/api';
import { AuthService } from '../../core/auth';
import { errorMessage } from '../../core/messages';

/** Landing page for the link in the confirmation email (?userId=…&code=…). */
@Component({
  selector: 'app-confirm-email',
  imports: [RouterLink],
  template: `
    <h1 i18n="@@confirmTitle">تأكيد البريد الإلكتروني</h1>
    @switch (state()) {
      @case ('working') {
        <p class="muted" i18n="@@loading">جارٍ التحميل…</p>
      }
      @case ('done') {
        <div class="alert alert-success" role="status" i18n="@@confirmDone">تم تأكيد بريدك وتفعيل حسابك. أهلًا بك!</div>
        <a class="btn btn-primary full" routerLink="/book" i18n="@@homeCta">احجز جلسة</a>
      }
      @case ('failed') {
        <div class="alert alert-error" role="alert">{{ error() }}</div>
        <div class="links"><a routerLink="/login" i18n="@@registerToLogin">الذهاب إلى تسجيل الدخول</a></div>
      }
    }
  `,
  styleUrl: './auth.scss',
})
export class ConfirmEmail implements OnInit {
  private readonly auth = inject(AuthService);

  readonly userId = input<string>();
  readonly code = input<string>();

  protected readonly state = signal<'working' | 'done' | 'failed'>('working');
  protected readonly error = signal('');

  ngOnInit(): void {
    const userId = Number(this.userId());
    const code = this.code();
    if (!userId || !code) {
      this.fail('invalid_link');
      return;
    }
    this.auth.confirmEmail(userId, code).subscribe({
      next: () => this.state.set('done'),
      error: err => this.fail(apiErrorCode(err)),
    });
  }

  private fail(code: Parameters<typeof errorMessage>[0]): void {
    this.error.set(errorMessage(code));
    this.state.set('failed');
  }
}
