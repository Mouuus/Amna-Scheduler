import { Component, LOCALE_ID, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import { formatPrice } from '../../core/format';
import { toAppLocale } from '../../core/locale';

@Component({
  selector: 'app-home',
  imports: [RouterLink],
  template: `
    <section class="hero">
      <h1 i18n="@@homeTitle">احجز جلستك بسهولة</h1>
      <p class="lead" i18n="@@homeSubtitle">جلسات دعم وتوجيه عبر الهاتف، مدة الجلسة ساعة واحدة.</p>
      <a class="btn btn-primary btn-lg" routerLink="/book" i18n="@@homeCta">احجز جلسة</a>
    </section>

    <section class="steps">
      <div class="card step">
        <span class="step-no">1</span>
        <p i18n="@@homeStep1">اختر اليوم والساعة المناسبة لك.</p>
      </div>
      <div class="card step">
        <span class="step-no">2</span>
        @if (price(); as p) {
          <p i18n="@@homeStep2">حوّل {{ p }} جنيه على فودافون كاش.</p>
        }
      </div>
      <div class="card step">
        <span class="step-no">3</span>
        <p i18n="@@homeStep3">اتصل بنا في موعد الجلسة.</p>
      </div>
    </section>
  `,
  styles: `
    .hero { text-align: center; padding: 40px 0 32px; }
    h1 { margin: 0 0 8px; color: var(--brand); font-size: 1.9rem; }
    .lead { color: var(--muted); margin: 0 0 24px; }
    .steps { display: grid; gap: 12px; grid-template-columns: repeat(auto-fit, minmax(200px, 1fr)); }
    .step { display: flex; gap: 12px; align-items: center; }
    .step p { margin: 0; }
    .step-no {
      flex: none; width: 32px; height: 32px; border-radius: 50%;
      display: grid; place-items: center; background: var(--brand-soft); color: var(--brand); font-weight: 700;
    }
  `
})
export class Home {
  private readonly locale = toAppLocale(inject(LOCALE_ID));
  protected readonly price = signal<string | null>(null);

  constructor() {
    inject(Api).info().subscribe({
      next: info => this.price.set(formatPrice(info.sessionPriceEgp, this.locale)),
      error: () => this.price.set(formatPrice(250, this.locale)),
    });
  }
}
