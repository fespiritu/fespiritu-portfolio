import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { ApiService, readProblem } from '../../core/api.service';
import { RuntimeConfig } from '../../core/runtime-config';
import { CaseAgingReport, CaseAgingRow, Lookups, isoDate } from '../../core/models';

type FieldId = 'r-from' | 'r-to' | 'r-office';
type Count = 'received' | 'openCount' | 'open_0_15' | 'open_16_30' | 'open_31_45' | 'open_46_60' | 'open_Over60' | 'overdueOpen' | 'decided' | 'decidedOnTime';

const SAMPLE_PDF = 'assets/CaseAgingReport.pdf';

@Component({
  selector: 'app-case-aging',
  imports: [DatePipe, DecimalPipe],
  templateUrl: './case-aging.html',
  styleUrl: './case-aging.scss',
})
export class CaseAgingPage {
  private readonly api = inject(ApiService);
  protected readonly demo = inject(RuntimeConfig).demo;

  protected readonly counts: { key: Count; label: string }[] = [
    { key: 'received', label: 'Received' },
    { key: 'openCount', label: 'Open' },
    { key: 'open_0_15', label: 'Open 0–15 days' },
    { key: 'open_16_30', label: 'Open 16–30 days' },
    { key: 'open_31_45', label: 'Open 31–45 days' },
    { key: 'open_46_60', label: 'Open 46–60 days' },
    { key: 'open_Over60', label: 'Open over 60 days' },
    { key: 'overdueOpen', label: 'Open past standard (overdue)' },
    { key: 'decided', label: 'Decided' },
    { key: 'decidedOnTime', label: 'Decided on time' },
  ];

  protected readonly lookups = signal<Lookups | null>(null);
  protected readonly office = signal('ALL');
  protected readonly from = signal(isoDate(new Date(Date.now() - 90 * 86_400_000)));
  protected readonly to = signal(isoDate(new Date()));
  protected readonly report = signal<CaseAgingReport | null>(null);
  protected readonly loading = signal(false);
  protected readonly errors = signal<{ field: FieldId | null; message: string }[]>([]);
  protected readonly pdfStatus = signal('');
  protected readonly samplePdf = signal<string | null>(null);

  protected readonly fromError = computed(() => this.errors().find((e) => e.field === 'r-from')?.message ?? null);
  protected readonly toError = computed(() => this.errors().find((e) => e.field === 'r-to')?.message ?? null);

  /** True when the demo answered with its snapshot range instead of the range asked for. */
  protected readonly rangeDiffers = computed(() => {
    const r = this.report();
    return !!r && (r.from !== this.requested().from || r.to !== this.requested().to);
  });
  private readonly requested = signal({ from: '', to: '' });

  protected readonly officeName = computed(() => {
    const r = this.report();
    if (!r || r.office === 'ALL') return 'all offices';
    return this.lookups()?.offices.find((o) => o.officeCode === r.office)?.name ?? r.office;
  });

  protected readonly totals = computed(() => {
    const rows = this.report()?.rows ?? [];
    const sum = (k: Count) => rows.reduce((t, r) => t + r[k], 0);
    const total = Object.fromEntries(this.counts.map((c) => [c.key, sum(c.key)])) as Record<Count, number>;
    const decided = total.decided;
    // Weighted by decisions, so the total matches what the procedure would return for one group.
    const avg = decided ? rows.reduce((t, r) => t + (r.avgDaysToDecision ?? 0) * r.decided, 0) / decided : null;
    return { ...total, timelinessPct: decided ? (100 * total.decidedOnTime) / decided : null, avgDaysToDecision: avg };
  });

  constructor() {
    this.api.lookups().subscribe({ next: (l) => this.lookups.set(l) });
    this.run();
    if (this.demo) {
      // A PDF rendered by the local report server can be added to the demo as a static sample.
      fetch(SAMPLE_PDF, { method: 'HEAD' })
        .then((r) => this.samplePdf.set(r.ok && (r.headers.get('content-type') ?? '').includes('pdf') ? SAMPLE_PDF : null))
        .catch(() => this.samplePdf.set(null));
    }
  }

  protected submit(event: Event): void {
    event.preventDefault();
    const form = new FormData(event.target as HTMLFormElement);
    this.office.set((form.get('office') as string) || 'ALL');
    this.from.set((form.get('from') as string) ?? '');
    this.to.set((form.get('to') as string) ?? '');

    const errors: { field: 'r-from' | 'r-to'; message: string }[] = [];
    if (!this.from()) errors.push({ field: 'r-from', message: 'Enter the start date.' });
    if (!this.to()) errors.push({ field: 'r-to', message: 'Enter the end date.' });
    if (!errors.length && this.from() > this.to()) errors.push({ field: 'r-from', message: 'The start date must be on or before the end date.' });
    if (!errors.length && (Date.parse(this.to()) - Date.parse(this.from())) / 86_400_000 > 366) {
      errors.push({ field: 'r-to', message: 'The date range can be at most one year (366 days).' });
    }
    this.errors.set(errors);
    if (errors.length) {
      setTimeout(() => document.getElementById('report-errors')?.focus());
      return;
    }
    this.run();
  }

  protected focusField(event: Event, id: string | null): void {
    event.preventDefault();
    if (id) document.getElementById(id)?.focus();
  }

  protected downloadPdf(): void {
    this.pdfStatus.set('Requesting the PDF from SQL Server Reporting Services…');
    this.api.caseAgingPdf(this.office(), this.from(), this.to()).subscribe({
      next: (blob) => {
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `case-aging-${this.office()}-${this.from()}-${this.to()}.pdf`;
        a.click();
        setTimeout(() => URL.revokeObjectURL(url), 10_000);
        this.pdfStatus.set('PDF downloaded.');
      },
      error: async (e) => {
        const p = await readProblem(e);
        this.pdfStatus.set(
          p.status === 503
            ? 'The PDF is rendered by SQL Server Reporting Services, which needs the local report server. The table on this page comes from the same stored procedure.'
            : `The PDF could not be produced: ${p.message}`,
        );
      },
    });
  }

  protected pct(value: number | null): string {
    return value === null ? '–' : `${value.toFixed(1)}%`;
  }

  protected rowLabel(r: CaseAgingRow): string {
    return `${r.officeName}, ${r.programName}`;
  }

  private run(): void {
    this.loading.set(true);
    this.requested.set({ from: this.from(), to: this.to() });
    this.api.caseAging(this.office(), this.from(), this.to()).subscribe({
      next: (r) => {
        this.report.set(r);
        this.loading.set(false);
      },
      error: async (e) => {
        const p = await readProblem(e);
        const fieldFor = (k: string): FieldId | null => (k === 'from' ? 'r-from' : k === 'to' ? 'r-to' : k === 'office' ? 'r-office' : null);
        const errs = Object.entries(p.fields).flatMap(([k, ms]) => ms.map((message) => ({ field: fieldFor(k.toLowerCase()), message })));
        this.errors.set(errs.length ? errs : [{ field: null, message: p.message }]);
        this.loading.set(false);
        setTimeout(() => document.getElementById('report-errors')?.focus());
      },
    });
  }
}
