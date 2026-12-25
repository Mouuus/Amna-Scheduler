import { Component, ElementRef, LOCALE_ID, inject, output, signal, viewChild, afterNextRender } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Api } from '../../core/api';
import { toAppLocale } from '../../core/locale';
import { renderGoogleButton } from '../../core/google';

/** "Continue with Google". Hidden entirely if Google sign-in isn't configured or can't load. */
@Component({
  selector: 'app-google-button',
  template: `
    @if (available()) {
      <div class="divider" i18n="@@authOr">أو</div>
    }
    <div #host class="google"></div>
  `,
  styleUrl: './auth.scss',
  styles: [':host { max-width: none; }'],
})
export class GoogleButton {
  private readonly api = inject(Api);
  private readonly locale = toAppLocale(inject(LOCALE_ID));
  private readonly host = viewChild.required<ElementRef<HTMLElement>>('host');

  readonly token = output<string>();
  protected readonly available = signal(false);

  constructor() {
    afterNextRender(async () => {
      try {
        const info = await firstValueFrom(this.api.info());
        if (!info.googleClientId) return;
        await renderGoogleButton(this.host().nativeElement, info.googleClientId, this.locale, t => this.token.emit(t));
        this.available.set(true);
      } catch {
        // No Google button (blocked script, offline…); email sign-in still works.
      }
    });
  }
}
