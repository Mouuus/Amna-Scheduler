import { Component, OnInit, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { AdminApi, AdminSettings } from '../../core/admin-api';
import { apiErrorCode } from '../../core/api';
import { errorMessage } from '../../core/messages';
import { egyptianMobileValidator, normalizePhone } from '../../core/phone';

@Component({
  selector: 'app-admin-settings',
  imports: [ReactiveFormsModule],
  template: `
    <h1 i18n="@@adminSettingsTitle">الإعدادات</h1>
    <p class="muted" i18n="@@adminSettingsHint">التغييرات تنطبق على الحجوزات الجديدة فقط.</p>

    @if (error(); as message) {
      <div class="alert alert-error" role="alert">{{ message }}</div>
    }

    @if (loading()) {
      <p class="muted" i18n="@@loading">جارٍ التحميل…</p>
    } @else {
      <form [formGroup]="form" (ngSubmit)="save()" novalidate>
        <section class="card">
          <h2 i18n="@@adminSettingsSessions">الجلسات</h2>
          <div class="grid">
            <div class="field">
              <label for="sessionMinutes" i18n="@@adminSessionMinutes">مدة الجلسة (دقيقة)</label>
              <input id="sessionMinutes" type="number" formControlName="sessionMinutes" min="15" max="240" />
            </div>
            <div class="field">
              <label for="startIntervalMinutes" i18n="@@adminStartInterval">تبدأ الجلسات كل (دقيقة)</label>
              <input id="startIntervalMinutes" type="number" formControlName="startIntervalMinutes" min="15" max="240" />
            </div>
            <div class="field">
              <label for="bufferMinutes" i18n="@@adminBuffer">راحة بين الجلسات (دقيقة)</label>
              <input id="bufferMinutes" type="number" formControlName="bufferMinutes" min="0" max="120" />
            </div>
            <div class="field">
              <label for="sessionPriceEgp" i18n="@@adminPrice">سعر الساعة (جنيه)</label>
              <input id="sessionPriceEgp" type="number" formControlName="sessionPriceEgp" min="0" />
            </div>
          </div>
        </section>

        <section class="card">
          <h2 i18n="@@adminSettingsRules">قواعد الحجز</h2>
          <div class="grid">
            <div class="field">
              <label for="minNoticeHours" i18n="@@adminMinNotice">أقل مدة قبل الموعد للحجز (ساعة)</label>
              <input id="minNoticeHours" type="number" formControlName="minNoticeHours" min="0" max="168" />
            </div>
            <div class="field">
              <label for="maxDaysAhead" i18n="@@adminMaxDays">يمكن الحجز حتى (يوم مقدمًا)</label>
              <input id="maxDaysAhead" type="number" formControlName="maxDaysAhead" min="1" max="180" />
            </div>
            <div class="field">
              <label for="cancellationCutoffHours" i18n="@@adminCutoff">آخر موعد للإلغاء أو التغيير (ساعة قبل الجلسة)</label>
              <input id="cancellationCutoffHours" type="number" formControlName="cancellationCutoffHours" min="0" max="168" />
              <span class="hint" i18n="@@adminCutoffHint">0 = يمكن الإلغاء حتى بداية الجلسة.</span>
            </div>
            <div class="field">
              <label for="maxUpcomingSlotsPerClient" i18n="@@adminMaxUpcoming">أقصى عدد ساعات قادمة للعميل</label>
              <input id="maxUpcomingSlotsPerClient" type="number" formControlName="maxUpcomingSlotsPerClient" min="1" max="10" />
            </div>
            <div class="field">
              <label for="reminderHoursBefore" i18n="@@adminReminder">إرسال التذكير قبل الجلسة بـ (ساعة)</label>
              <input id="reminderHoursBefore" type="number" formControlName="reminderHoursBefore" min="1" max="72" />
            </div>
          </div>
        </section>

        <section class="card">
          <h2 i18n="@@adminSettingsContact">أرقام التواصل والدفع</h2>
          <div class="grid">
            <div class="field">
              <label for="callNumber" i18n="@@adminCallNumber">رقم الاتصال للجلسات</label>
              <input id="callNumber" class="ltr-input" type="tel" formControlName="callNumber" />
            </div>
            <div class="field">
              <label for="vodafoneCashNumber" i18n="@@adminCashNumber">رقم فودافون كاش</label>
              <input id="vodafoneCashNumber" class="ltr-input" type="tel" formControlName="vodafoneCashNumber" />
            </div>
            <div class="field">
              <label for="whatsAppNumber" i18n="@@adminWhatsAppNumber">رقم واتساب (اختياري)</label>
              <input id="whatsAppNumber" class="ltr-input" type="tel" formControlName="whatsAppNumber" />
              <span class="hint" i18n="@@adminWhatsAppHint">يظهر للعميل زر "راسلنا على واتساب" إذا أضفتِ رقمًا.</span>
            </div>
          </div>
        </section>

        @if (form.invalid && form.touched) {
          <p class="error-text" i18n="@@errValidation">من فضلك راجع البيانات المدخلة.</p>
        }
        <div class="save-row">
          <button type="submit" class="btn btn-primary" [disabled]="saving()" i18n="@@adminSave">حفظ</button>
          @if (saved()) {
            <span class="saved" role="status" i18n="@@adminSaved">تم الحفظ</span>
          }
        </div>
      </form>
    }
  `,
  styleUrl: './admin.scss',
  styles: `
    form { display: flex; flex-direction: column; gap: 14px; }
    section h2 { margin-top: 0; }
    .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 0 16px; }
    .save-row { display: flex; align-items: center; gap: 12px; }
    .error-text { color: var(--danger); margin: 0; }
  `,
})
export class AdminSettingsPage implements OnInit {
  private readonly api = inject(AdminApi);
  private timeZone = 'Africa/Cairo';

  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly saved = signal(false);
  protected readonly error = signal<string | null>(null);

  private readonly fb = inject(NonNullableFormBuilder);
  protected readonly form = this.fb.group({
    sessionMinutes: [60, [Validators.required, Validators.min(15), Validators.max(240)]],
    startIntervalMinutes: [60, [Validators.required, Validators.min(15), Validators.max(240)]],
    bufferMinutes: [0, [Validators.required, Validators.min(0), Validators.max(120)]],
    minNoticeHours: [12, [Validators.required, Validators.min(0), Validators.max(168)]],
    maxDaysAhead: [30, [Validators.required, Validators.min(1), Validators.max(180)]],
    cancellationCutoffHours: [0, [Validators.required, Validators.min(0), Validators.max(168)]],
    reminderHoursBefore: [24, [Validators.required, Validators.min(1), Validators.max(72)]],
    maxUpcomingSlotsPerClient: [2, [Validators.required, Validators.min(1), Validators.max(10)]],
    sessionPriceEgp: [250, [Validators.required, Validators.min(0), Validators.max(100000)]],
    callNumber: ['', [Validators.required, egyptianMobileValidator]],
    vodafoneCashNumber: ['', [Validators.required, egyptianMobileValidator]],
    whatsAppNumber: ['', [egyptianMobileValidator]],
  });

  ngOnInit(): void {
    this.api.settings().subscribe({
      next: s => this.apply(s),
      error: err => {
        this.error.set(errorMessage(apiErrorCode(err)));
        this.loading.set(false);
      },
    });
    this.form.valueChanges.subscribe(() => this.saved.set(false));
  }

  protected save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    this.saving.set(true);
    this.error.set(null);
    this.api.saveSettings({
      ...v,
      callNumber: normalizePhone(v.callNumber),
      vodafoneCashNumber: normalizePhone(v.vodafoneCashNumber),
      whatsAppNumber: v.whatsAppNumber ? normalizePhone(v.whatsAppNumber) : '',
      timeZone: this.timeZone,
    }).subscribe({
      next: s => {
        this.apply(s);
        this.saving.set(false);
        this.saved.set(true);
      },
      error: err => {
        this.error.set(errorMessage(apiErrorCode(err)));
        this.saving.set(false);
      },
    });
  }

  private apply(s: AdminSettings): void {
    this.timeZone = s.timeZone;
    this.form.reset({ ...s }, { emitEvent: false });
    this.loading.set(false);
  }
}
