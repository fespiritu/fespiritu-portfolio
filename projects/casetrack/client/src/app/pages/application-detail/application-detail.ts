import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, ElementRef, computed, inject, input, signal, viewChild } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { ApiService, readProblem } from '../../core/api.service';
import { RuntimeConfig } from '../../core/runtime-config';
import { ApplicationDetail, Lookups, isoDate } from '../../core/models';

const MIN_NOTE = 10;

/** One problem shown in the error summary; fieldId is the control the link moves focus to. */
interface FormError {
  fieldId: 'new-status' | 'note' | null;
  message: string;
}

@Component({
  selector: 'app-application-detail',
  imports: [RouterLink, DatePipe, CurrencyPipe],
  templateUrl: './application-detail.html',
  styleUrl: './application-detail.scss',
})
export class ApplicationDetailPage {
  private readonly api = inject(ApiService);
  private readonly title = inject(Title);
  protected readonly demo = inject(RuntimeConfig).demo;

  /** Bound from the :id route parameter. */
  readonly id = input.required<string>();

  protected readonly minNote = MIN_NOTE;
  protected readonly app = signal<ApplicationDetail | null>(null);
  protected readonly lookups = signal<Lookups | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly notice = signal('');
  protected readonly errors = signal<FormError[]>([]);
  /** True after a 409 "changed by someone else": the only fix is to reload. */
  protected readonly stale = signal(false);
  protected readonly busy = signal(false);
  protected readonly selected = signal('');

  protected readonly statusError = computed(() => this.errors().find((e) => e.fieldId === 'new-status')?.message ?? null);
  protected readonly noteError = computed(() => this.errors().find((e) => e.fieldId === 'note')?.message ?? null);
  protected readonly noteRequired = computed(
    () => this.app()?.nextStatuses.find((s) => s.statusCode === this.selected())?.requiresNote ?? false,
  );
  protected readonly needNote = computed(() =>
    (this.app()?.nextStatuses ?? []).filter((s) => s.requiresNote).map((s) => s.name),
  );

  private readonly summary = viewChild<ElementRef<HTMLElement>>('summary');
  private readonly form = viewChild<ElementRef<HTMLFormElement>>('form');

  constructor() {
    this.api.lookups().subscribe({ next: (l) => this.lookups.set(l) });
  }

  ngOnInit(): void {
    this.load();
  }

  protected statusName(code: string | null): string {
    return this.lookups()?.statuses.find((s) => s.statusCode === code)?.name ?? code ?? '';
  }

  protected isMaskedDate(iso: string): boolean {
    return iso.startsWith('1900-01-01');
  }

  protected isOverdue(a: ApplicationDetail): boolean {
    return !a.isFinal && a.dueOn.slice(0, 10) < isoDate(new Date());
  }

  protected choose(code: string): void {
    this.selected.set(code);
  }

  /** Error summary links move focus to the field (fragment links would fight the router's base href). */
  protected focusField(event: Event, id: string): void {
    event.preventDefault();
    const el = document.getElementById(id);
    // For the radio group, focus the first option rather than the fieldset.
    (el?.querySelector<HTMLElement>('input') ?? el)?.focus();
  }

  protected submit(event: Event): void {
    event.preventDefault();
    const a = this.app();
    if (!a || this.busy()) return;
    const form = new FormData(event.target as HTMLFormElement);
    const toStatus = (form.get('toStatus') as string | null) ?? '';
    const note = ((form.get('note') as string | null) ?? '').trim();
    this.notice.set('');
    this.stale.set(false);

    // Client-side check first (the database enforces the same rules, see below).
    const problems: FormError[] = [];
    const target = a.nextStatuses.find((s) => s.statusCode === toStatus);
    if (!target) problems.push({ fieldId: 'new-status', message: 'Choose the new status.' });
    if (target?.requiresNote && note.length < MIN_NOTE) {
      problems.push({
        fieldId: 'note',
        message: note.length
          ? `The note must be at least ${MIN_NOTE} characters; you entered ${note.length}.`
          : `Enter a note explaining why the application is moving to ${target.name}.`,
      });
    }
    if (problems.length) {
      this.showErrors(problems);
      return;
    }

    this.busy.set(true);
    this.api.changeStatus(a.applicationId, { toStatus, note: note || null, rowVersion: a.rowVersion }).subscribe({
      next: (updated) => {
        this.busy.set(false);
        this.errors.set([]);
        this.app.set(updated);
        this.selected.set('');
        this.form()?.nativeElement.reset();
        this.notice.set(`Status changed to ${updated.statusName}. The change is recorded in the history.`);
      },
      error: async (e) => {
        this.busy.set(false);
        this.showErrors(await this.mapServerError(e));
      },
    });
  }

  protected reload(): void {
    this.errors.set([]);
    this.stale.set(false);
    this.load(() => (this.notice.set('Application reloaded with the latest changes. Check it, then submit your change again.')));
  }

  protected simulateOtherEdit(): void {
    const a = this.app();
    if (!a) return;
    this.api.simulateOtherEdit(a.applicationId).subscribe(() =>
      this.notice.set('Another caseworker has now saved this application. Your copy is out of date: try a status change to see the conflict check.'),
    );
  }

  /** Maps RFC 7807 problem details from the API to the summary and to the field they concern. */
  private async mapServerError(e: unknown): Promise<FormError[]> {
    const p = await readProblem(e);
    if (p.status === 409 && /someone else/i.test(p.title + p.message)) {
      this.stale.set(true);
      return [{ fieldId: null, message: `${p.message} Your changes were not saved.` }];
    }
    if (p.status === 409) return [{ fieldId: 'new-status', message: p.message }];
    if (p.status === 422) return [{ fieldId: 'note', message: p.message }];
    if (p.status === 400 && Object.keys(p.fields).length) {
      return Object.entries(p.fields).flatMap(([key, messages]) => {
        const k = key.toLowerCase();
        if (k === 'rowversion') this.stale.set(true);
        const fieldId = k === 'tostatus' ? 'new-status' : k === 'note' ? 'note' : null;
        return messages.map((message) => ({ fieldId, message }) as FormError);
      });
    }
    return [{ fieldId: null, message: p.message }];
  }

  private showErrors(errors: FormError[]): void {
    this.errors.set(errors);
    // Move focus to the summary so it is read out and the links are next in the tab order (WCAG 3.3.1).
    setTimeout(() => this.summary()?.nativeElement.focus());
  }

  private load(done?: () => void): void {
    this.api.application(Number(this.id())).subscribe({
      next: (a) => {
        this.app.set(a);
        this.title.setTitle(`${a.caseNumber} · Application · CaseTrack`);
        done?.();
      },
      error: async (e) => {
        const p = await readProblem(e);
        this.loadError.set(p.status === 404 ? `Application ${this.id()} was not found.` : p.message);
      },
    });
  }
}
