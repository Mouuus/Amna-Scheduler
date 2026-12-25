import { Component } from '@angular/core';

@Component({
  selector: 'app-home',
  template: `
    <section class="hero">
      <h1 i18n="@@homeTitle">احجز جلستك بسهولة</h1>
      <p i18n="@@homeSubtitle">جلسات دعم وتوجيه عبر الهاتف، مدة الجلسة ساعة واحدة.</p>
      <p class="soon" i18n="@@homeComingSoon">الحجز الإلكتروني متاح قريبًا.</p>
    </section>
  `,
  styles: `
    .hero { text-align: center; padding: 48px 0; }
    h1 { margin: 0 0 8px; color: var(--brand); }
    .soon { color: var(--muted); }
  `
})
export class Home {}
