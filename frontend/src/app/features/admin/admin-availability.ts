import { DOCUMENT } from '@angular/common';
import { Component, LOCALE_ID, OnInit, computed, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { AdminApi, AvailabilityOverride, OverrideType, Weekday, WeeklyRule, toApiTime, toInputTime, weeklyProblems } from '../../core/admin-api';
import { apiErrorCode } from '../../core/api';
import { formatDay, formatTime, todayInCairo } from '../../core/format';
import { toAppLocale } from '../../core/locale';
import { errorMessage } from '../../core/messages';

/** The Egyptian week starts on Saturday. */
const WEEK: Weekday[] = ['Saturday', 'Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'];
const JS_DAY: Record<Weekday, number> = { Sunday: 0, Monday: 1, Tuesday: 2, Wednesday: 3, Thursday: 4, Friday: 5, Saturday: 6 };

interface EditableRange {
  key: number;
  dayOfWeek: Weekday;
  start: string; // HH:mm
  end: string; // HH:mm
}

@Component({
  selector: 'app-admin-availability',
  imports: [ReactiveFormsModule],
  template: `
    <h1 i18n="@@adminWeeklyTitle">ساعات العمل الأسبوعية</h1>
    <p class="muted" i18n="@@adminWeeklyHint">حددي الساعات المتاحة لكل يوم. تُقسَّم تلقائيًا إلى جلسات حسب مدة الجلسة في الإعدادات. الحجوزات الحالية لا تتأثر بالتغيير.</p>

    @if (error(); as message) {
      <div class="alert alert-error" role="alert">{{ message }}</div>
    }

    @if (loading()) {
      <p class="muted" i18n="@@loading">جارٍ التحميل…</p>
    } @else {
      <div class="card week">
        @for (day of week; track day) {
          <div class="day-row">
            <strong class="day-name">{{ dayName(day) }}</strong>
            <div class="ranges">
              @for (r of rangesFor(day); track r.key) {
                <span class="range">
                  <input type="time" step="900" [value]="r.start" (change)="setTime(r, 'start', $any($event.target).value)"
                         i18n-aria-label="@@adminFrom" aria-label="من" />
                  <span>–</span>
                  <input type="time" step="900" [value]="r.end" (change)="setTime(r, 'end', $any($event.target).value)"
                         i18n-aria-label="@@adminTo" aria-label="إلى" />
                  <button type="button" class="btn btn-sm icon" (click)="removeRange(r)" i18n-aria-label="@@adminRemove" aria-label="حذف">×</button>
                </span>
              } @empty {
                <span class="muted" i18n="@@adminDayOff">إجازة</span>
              }
              <button type="button" class="btn btn-sm" (click)="addRange(day)" i18n="@@adminAddHours">+ إضافة ساعات</button>
            </div>
          </div>
        }
        <p class="muted small" i18n="@@adminMidnightHint">لساعات تنتهي عند منتصف الليل اختاري 12:00 ص كوقت نهاية.</p>
        @if (weeklyProblem() === 'order') {
          <p class="error-text" i18n="@@adminRangeOrder">وقت النهاية يجب أن يكون بعد وقت البداية.</p>
        } @else if (weeklyProblem() === 'overlap') {
          <p class="error-text" i18n="@@adminRangeOverlap">يوجد تداخل بين الساعات في نفس اليوم.</p>
        }
        <div class="save-row">
          <button type="button" class="btn btn-primary" [disabled]="saving() || !!weeklyProblem() || !dirty()" (click)="saveWeekly()" i18n="@@adminSaveWeekly">حفظ ساعات العمل</button>
          @if (weeklySaved()) {
            <span class="saved" role="status" i18n="@@adminSaved">تم الحفظ</span>
          }
        </div>
      </div>

      <h1 class="section" i18n="@@adminOverridesTitle">أيام الإجازة والساعات الإضافية</h1>
      <p class="muted" i18n="@@adminOverridesHint">لتغيير يوم معين فقط: إجازة (اليوم كله أو جزء منه) أو ساعات إضافية خارج المعتاد.</p>

      <form class="card override-form" [formGroup]="overrideForm" (ngSubmit)="addOverride()" novalidate>
        <div class="grid">
          <div class="field">
            <label for="ov-date" i18n="@@adminDate">التاريخ</label>
            <input id="ov-date" type="date" formControlName="date" [min]="today" />
          </div>
          <div class="field">
            <label for="ov-type" i18n="@@adminType">النوع</label>
            <select id="ov-type" formControlName="type">
              <option value="Blocked" i18n="@@adminTypeBlocked">إجازة / غير متاح</option>
              <option value="Extra" i18n="@@adminTypeExtra">ساعات إضافية</option>
            </select>
          </div>
        </div>
        @if (overrideForm.controls.type.value === 'Blocked') {
          <label class="toggle">
            <input type="checkbox" formControlName="wholeDay" />
            <span i18n="@@adminWholeDay">اليوم كله</span>
          </label>
        }
        @if (needsTimes()) {
          <div class="grid">
            <div class="field">
              <label for="ov-start" i18n="@@adminFrom">من</label>
              <input id="ov-start" type="time" step="900" formControlName="start" />
            </div>
            <div class="field">
              <label for="ov-end" i18n="@@adminTo">إلى</label>
              <input id="ov-end" type="time" step="900" formControlName="end" />
            </div>
          </div>
        }
        <div class="field">
          <label for="ov-note" i18n="@@adminOverrideNote">ملاحظة (اختياري)</label>
          <input id="ov-note" formControlName="note" maxlength="200" />
        </div>
        @if (overrideError(); as message) {
          <p class="error-text">{{ message }}</p>
        }
        <button type="submit" class="btn btn-primary" [disabled]="saving()" i18n="@@adminAdd">إضافة</button>
      </form>

      @if (overrides().length === 0) {
        <p class="muted" i18n="@@adminNoOverrides">لا توجد تغييرات قادمة.</p>
      } @else {
        <ul class="overrides">
          @for (o of overrides(); track o.id) {
            <li class="card">
              <span>
                <strong>{{ formatDay(o.date) }}</strong>
                <br />
                @if (o.type === 'Blocked') {
                  <span class="badge badge-off" i18n="@@adminTypeBlockedShort">إجازة</span>
                } @else {
                  <span class="badge badge-ok" i18n="@@adminTypeExtraShort">ساعات إضافية</span>
                }
                @if (o.startTime && o.endTime) {
                  {{ formatTime(o.startTime) }} – {{ formatTime(o.endTime) }}
                } @else {
                  <ng-container i18n="@@adminWholeDay">اليوم كله</ng-container>
                }
                @if (o.note) { <span class="muted"> · {{ o.note }}</span> }
              </span>
              <button type="button" class="btn btn-danger btn-sm" (click)="deleteOverride(o)" i18n="@@adminRemove">حذف</button>
            </li>
          }
        </ul>
      }
    }
  `,
  styleUrl: './admin.scss',
  styles: `
    .week { display: flex; flex-direction: column; gap: 4px; }
    .day-row { display: flex; gap: 12px; align-items: flex-start; padding: 8px 0; border-bottom: 1px solid var(--border); }
    .day-name { min-width: 90px; padding-top: 6px; }
    .ranges { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; flex: 1; }
    .range { display: inline-flex; align-items: center; gap: 4px; }
    .range input { padding: 6px 8px; }
    .icon { min-width: 34px; padding: 0; }
    .small { font-size: 0.85rem; }
    .save-row { display: flex; align-items: center; gap: 12px; margin-top: 12px; }
    .section { margin-top: 32px; }
    .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(160px, 1fr)); gap: 0 12px; }
    .toggle { display: inline-flex; align-items: center; gap: 6px; margin-bottom: 12px; }
    .override-form { margin-bottom: 16px; }
    .overrides { list-style: none; padding: 0; display: flex; flex-direction: column; gap: 8px; }
    .overrides li { display: flex; justify-content: space-between; align-items: center; gap: 12px; }
    .error-text { color: var(--danger); }
    @media (max-width: 480px) { .day-row { flex-direction: column; gap: 6px; } }
  `,
})
export class AdminAvailability implements OnInit {
  private readonly api = inject(AdminApi);
  private readonly document = inject(DOCUMENT);
  private readonly locale = toAppLocale(inject(LOCALE_ID));
  private nextKey = 1;

  protected readonly week = WEEK;
  protected readonly today = todayInCairo();
  protected readonly ranges = signal<EditableRange[]>([]);
  /** The weekly rules as last loaded/saved, to know if there are unsaved changes. */
  private readonly savedSnapshot = signal('');
  protected readonly overrides = signal<AvailabilityOverride[]>([]);
  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly weeklySaved = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly overrideError = signal<string | null>(null);

  protected readonly rules = computed<WeeklyRule[]>(() =>
    this.ranges().map(r => ({ dayOfWeek: r.dayOfWeek, startTime: toApiTime(r.start), endTime: toApiTime(r.end) })));
  protected readonly weeklyProblem = computed(() => weeklyProblems(this.rules()));
  protected readonly dirty = computed(() => JSON.stringify(this.rules()) !== this.savedSnapshot());

  protected readonly overrideForm = inject(NonNullableFormBuilder).group({
    date: [this.today, [Validators.required]],
    type: ['Blocked' as OverrideType],
    wholeDay: [true],
    start: ['10:00'],
    end: ['14:00'],
    note: [''],
  });

  private readonly formValue = signal(this.overrideForm.getRawValue());
  protected readonly needsTimes = computed(() => this.formValue().type === 'Extra' || !this.formValue().wholeDay);

  protected readonly formatDay = (date: string) => formatDay(date, this.locale);
  protected readonly formatTime = (time: string) => formatTime(time, this.locale);

  private readonly weekdayFormat = new Intl.DateTimeFormat(this.locale === 'ar' ? 'ar-EG' : 'en-US', { weekday: 'long', timeZone: 'UTC' });
  // 1 Jan 2023 was a Sunday.
  protected readonly dayName = (day: Weekday) => this.weekdayFormat.format(new Date(Date.UTC(2023, 0, 1 + JS_DAY[day])));
  protected readonly rangesFor = (day: Weekday) =>
    this.ranges().filter(r => r.dayOfWeek === day).sort((a, b) => a.start.localeCompare(b.start));

  constructor() {
    this.overrideForm.valueChanges.subscribe(() => this.formValue.set(this.overrideForm.getRawValue()));
  }

  ngOnInit(): void {
    this.api.availability().subscribe({
      next: a => {
        this.setWeekly(a.weekly);
        this.overrides.set(a.overrides);
        this.loading.set(false);
      },
      error: err => {
        this.error.set(errorMessage(apiErrorCode(err)));
        this.loading.set(false);
      },
    });
  }

  protected addRange(day: Weekday): void {
    const existing = this.rangesFor(day);
    const last = existing[existing.length - 1];
    // Suggest the 4 hours after the last range, or 10:00–14:00.
    const start = last ? last.end : '10:00';
    const [h, m] = start.split(':').map(Number);
    const end = `${String(Math.min(h + 4, 23)).padStart(2, '0')}:${String(m).padStart(2, '0')}`;
    this.ranges.update(list => [...list, { key: this.nextKey++, dayOfWeek: day, start, end }]);
    this.weeklySaved.set(false);
  }

  protected removeRange(range: EditableRange): void {
    this.ranges.update(list => list.filter(r => r.key !== range.key));
    this.weeklySaved.set(false);
  }

  protected setTime(range: EditableRange, field: 'start' | 'end', value: string): void {
    if (!value) return;
    this.ranges.update(list => list.map(r => (r.key === range.key ? { ...r, [field]: value } : r)));
    this.weeklySaved.set(false);
  }

  protected saveWeekly(): void {
    this.saving.set(true);
    this.error.set(null);
    this.api.saveWeekly(this.rules()).subscribe({
      next: a => {
        this.setWeekly(a.weekly);
        this.saving.set(false);
        this.weeklySaved.set(true);
      },
      error: err => {
        this.error.set(errorMessage(apiErrorCode(err)));
        this.saving.set(false);
      },
    });
  }

  protected addOverride(): void {
    const v = this.overrideForm.getRawValue();
    const withTimes = this.needsTimes();
    if (!v.date || (withTimes && (!v.start || !v.end))) {
      this.overrideError.set(errorMessage('validation'));
      return;
    }
    this.saving.set(true);
    this.overrideError.set(null);
    this.api.addOverride({
      date: v.date,
      type: v.type,
      startTime: withTimes ? toApiTime(v.start) : null,
      endTime: withTimes ? toApiTime(v.end) : null,
      note: v.note.trim() || null,
    }).subscribe({
      next: o => {
        this.overrides.update(list => [...list, o].sort((a, b) => a.date.localeCompare(b.date)));
        this.overrideForm.patchValue({ note: '' });
        this.saving.set(false);
      },
      error: err => {
        this.overrideError.set(errorMessage(apiErrorCode(err)));
        this.saving.set(false);
      },
    });
  }

  protected deleteOverride(o: AvailabilityOverride): void {
    if (!this.document.defaultView?.confirm($localize`:@@adminDeleteConfirm:حذف هذا التغيير؟`)) return;
    this.api.deleteOverride(o.id).subscribe({
      next: () => this.overrides.update(list => list.filter(x => x.id !== o.id)),
      error: err => this.error.set(errorMessage(apiErrorCode(err))),
    });
  }

  private setWeekly(rules: WeeklyRule[]): void {
    this.ranges.set(rules.map(r => ({
      key: this.nextKey++,
      dayOfWeek: r.dayOfWeek,
      start: toInputTime(r.startTime),
      end: toInputTime(r.endTime),
    })));
    this.savedSnapshot.set(JSON.stringify(this.rules()));
  }
}
