import { DOCUMENT } from '@angular/common';
import { Component, LOCALE_ID, inject } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { directionFor, pathForLocale, toAppLocale } from './core/locale';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink],
  templateUrl: './app.html',
  styleUrl: './app.scss'
})
export class App {
  private readonly document = inject(DOCUMENT);
  protected readonly locale = toAppLocale(inject(LOCALE_ID));
  protected readonly otherLocale = this.locale === 'ar' ? 'en' : 'ar';

  constructor() {
    const html = this.document.documentElement;
    html.lang = this.locale;
    html.dir = directionFor(this.locale);
    this.document.title = $localize`:@@pageTitle:مركز السلام والدعم النفسي`;
  }

  protected switchLanguage(): void {
    const { pathname, search, hash } = this.document.location;
    this.document.location.assign(pathForLocale(pathname, this.otherLocale) + search + hash);
  }
}
