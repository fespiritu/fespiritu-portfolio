import { DatePipe, DecimalPipe, UpperCasePipe } from '@angular/common';
import { Component, ElementRef, computed, inject, input, signal, viewChild } from '@angular/core';
import { Observable } from 'rxjs';
import { RouterLink } from '@angular/router';
import { ApiService, problemMessage } from '../../core/api.service';
import { FindingDetail, FindingStatus, Lookups, STATUS_LABEL, Ticket, VerificationMethod } from '../../core/models';

type ActionKind = 'validate' | 'falsePositive' | 'assign' | 'start' | 'close' | 'reopen';

interface ActionDef {
  kind: ActionKind;
  label: string;
  title: string;
  danger?: boolean;
}

/** Which button leads to which status. Only moves the API lists in nextStatuses are shown. */
const ACTION_FOR_STATUS: Record<FindingStatus, (current: FindingStatus) => ActionDef> = {
  Validated: (current) =>
    current === 'Closed'
      ? { kind: 'reopen', label: 'Reopen', title: 'Reopen this finding' }
      : { kind: 'validate', label: 'Validate (true positive)', title: 'Validate as a true positive' },
  FalsePositive: () => ({ kind: 'falsePositive', label: 'Mark false positive', title: 'Mark as a false positive', danger: true }),
  Assigned: () => ({ kind: 'assign', label: 'Assign to team', title: 'Assign to a remediation team' }),
  RemediationInProgress: () => ({ kind: 'start', label: 'Start remediation', title: 'Record that remediation has started' }),
  Closed: () => ({ kind: 'close', label: 'Close as verified', title: 'Close with verification evidence' }),
  New: () => ({ kind: 'reopen', label: 'Reopen', title: 'Reopen this false positive' }),
};

const MIN_TEXT = 20;

@Component({
  selector: 'app-finding-detail',
  imports: [RouterLink, DatePipe, DecimalPipe, UpperCasePipe],
  templateUrl: './finding-detail.html',
  styleUrl: './finding-detail.scss',
})
export class FindingDetailPage {
  private readonly api = inject(ApiService);

  /** Bound from the :id route parameter. */
  readonly id = input.required<string>();

  protected readonly statusLabel = STATUS_LABEL;
  protected readonly minText = MIN_TEXT;
  protected readonly finding = signal<FindingDetail | null>(null);
  protected readonly lookups = signal<Lookups | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly ticket = signal<Ticket | null>(null);
  protected readonly copyStatus = signal('');

  protected readonly action = signal<ActionDef | null>(null);
  protected readonly actionError = signal<string | null>(null);
  protected readonly fieldError = signal<string | null>(null);
  protected readonly busy = signal(false);

  protected readonly actions = computed<ActionDef[]>(() => {
    const f = this.finding();
    return f ? f.nextStatuses.map((s) => ACTION_FOR_STATUS[s](f.summary.status)) : [];
  });

  protected readonly canTicket = computed(() => {
    const s = this.finding()?.summary.status;
    return s === 'Validated' || s === 'Assigned' || s === 'RemediationInProgress';
  });

  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');
  private returnFocus: HTMLElement | null = null;

  constructor() {
    this.api.lookups().subscribe({ next: (l) => this.lookups.set(l) });
  }

  ngOnInit(): void {
    this.load();
  }

  protected open(action: ActionDef, event: Event): void {
    this.returnFocus = event.currentTarget as HTMLElement;
    this.action.set(action);
    this.actionError.set(null);
    this.fieldError.set(null);
    // Native modal dialog: focus moves in, Tab stays inside, Escape closes (WCAG 2.1.2, 2.4.3).
    setTimeout(() => this.dialog()?.nativeElement.showModal());
  }

  protected cancel(): void {
    this.dialog()?.nativeElement.close();
  }

  protected onDialogClose(): void {
    this.action.set(null);
    this.returnFocus?.focus();
  }

  protected submit(event: Event): void {
    event.preventDefault();
    const f = this.finding();
    const a = this.action();
    if (!f || !a) return;

    const form = new FormData(event.target as HTMLFormElement);
    const text = ((form.get('text') as string | null) ?? '').trim();
    const id = f.summary.id;

    const needsText = a.kind === 'falsePositive' || a.kind === 'close' || a.kind === 'reopen';
    if (needsText && text.length < MIN_TEXT) {
      this.fieldError.set(`Enter at least ${MIN_TEXT} characters. You entered ${text.length}.`);
      (event.target as HTMLFormElement).querySelector<HTMLElement>('#action-text')?.focus();
      return;
    }

    let call: Observable<FindingDetail>;
    switch (a.kind) {
      case 'validate': call = this.api.validate(id, text || null); break;
      case 'falsePositive': call = this.api.markFalsePositive(id, text); break;
      case 'assign': call = this.api.assign(id, Number(form.get('teamId'))); break;
      case 'start': call = this.api.startRemediation(id, text || null); break;
      case 'close': call = this.api.close(id, form.get('method') as VerificationMethod, text); break;
      case 'reopen': call = this.api.reopen(id, text); break;
    }

    this.busy.set(true);
    call.subscribe({
      next: (updated) => {
        this.busy.set(false);
        this.finding.set(updated);
        this.notice.set(`${a.title}: done. Status is now ${STATUS_LABEL[updated.summary.status]}.`);
        this.ticket.set(null);
        this.cancel();
      },
      error: (e) => {
        this.busy.set(false);
        const p = problemMessage(e);
        this.actionError.set(p.message);
        const firstField = Object.values(p.fields)[0]?.[0];
        if (firstField) this.fieldError.set(firstField);
      },
    });
  }

  protected createTicket(): void {
    const f = this.finding();
    if (!f) return;
    this.api.ticket(f.summary.id).subscribe({
      next: (t) => {
        this.ticket.set(t);
        this.notice.set(`Ticket ${t.ticketId} prepared for ${t.assignedTeam}.`);
        this.load(false);
      },
      error: (e) => this.error.set(problemMessage(e).message),
    });
  }

  protected async copyTicket(): Promise<void> {
    const t = this.ticket();
    if (!t) return;
    try {
      await navigator.clipboard.writeText(t.markdown);
      this.copyStatus.set('Ticket text copied to the clipboard.');
    } catch {
      this.copyStatus.set('Copy failed: select the text and copy it manually.');
    }
  }

  protected ticketJsonUrl(t: Ticket): string {
    return 'data:application/json;charset=utf-8,' + encodeURIComponent(JSON.stringify(t, null, 2));
  }

  private load(resetNotice = true): void {
    if (resetNotice) this.notice.set(null);
    this.api.finding(Number(this.id())).subscribe({
      next: (f) => this.finding.set(f),
      error: (e) => this.error.set(problemMessage(e).message),
    });
  }
}
