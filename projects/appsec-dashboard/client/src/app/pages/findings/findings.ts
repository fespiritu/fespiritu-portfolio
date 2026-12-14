import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Params, Router, RouterLink } from '@angular/router';
import { ApiService, problemMessage } from '../../core/api.service';
import {
  FindingFilter,
  FindingListItem,
  FindingSort,
  FindingStatus,
  Lookups,
  PagedResult,
  RISK_LEVELS,
  RiskLevel,
  STATUS_LABEL,
  STATUSES,
} from '../../core/models';

const DEFAULT_FILTER: FindingFilter = { sort: 'Priority', descending: true, page: 1, pageSize: 25, openOnly: true };

interface Column {
  key: FindingSort | null;
  label: string;
  numeric?: boolean;
}

@Component({
  selector: 'app-findings',
  imports: [RouterLink, DatePipe, DecimalPipe],
  templateUrl: './findings.html',
  styleUrl: './findings.scss',
})
export class FindingsPage {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  protected readonly levels = RISK_LEVELS;
  protected readonly statuses = STATUSES;
  protected readonly statusLabel = STATUS_LABEL;

  protected readonly columns: Column[] = [
    { key: 'Title', label: 'Finding' },
    { key: 'Application', label: 'Application' },
    { key: 'Severity', label: 'Severity' },
    { key: 'Cvss', label: 'CVSS', numeric: true },
    { key: 'Priority', label: 'Priority' },
    { key: 'Status', label: 'Status' },
    { key: null, label: 'Assigned team' },
    { key: 'FirstSeen', label: 'First seen' },
  ];

  protected readonly filter = signal<FindingFilter>(DEFAULT_FILTER);
  protected readonly result = signal<PagedResult<FindingListItem> | null>(null);
  protected readonly lookups = signal<Lookups | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  /** Announced politely after every load, so screen reader users hear the effect of a filter or sort. */
  protected readonly summary = computed(() => {
    const r = this.result();
    if (!r) return '';
    if (r.totalCount === 0) return 'No findings match these filters.';
    const first = (r.page - 1) * r.pageSize + 1;
    const last = Math.min(r.page * r.pageSize, r.totalCount);
    const f = this.filter();
    const sort = this.columns.find((c) => c.key === f.sort)?.label ?? f.sort;
    return `Showing ${first} to ${last} of ${r.totalCount} findings, sorted by ${sort} ${f.descending ? 'descending' : 'ascending'}.`;
  });

  constructor() {
    this.api.lookups().subscribe({ next: (l) => this.lookups.set(l) });
    inject(ActivatedRoute).queryParams.subscribe((params) => {
      this.filter.set(this.fromParams(params));
      this.load();
    });
  }

  protected applyFilters(event: Event): void {
    event.preventDefault();
    const form = new FormData(event.target as HTMLFormElement);
    const text = (k: string) => (form.get(k) as string | null)?.trim() || undefined;
    const num = (k: string) => (text(k) ? Number(text(k)) : undefined);
    this.navigate({
      ...this.filter(),
      search: text('search'),
      applicationId: num('applicationId'),
      scannerId: num('scannerId'),
      severity: text('severity') as RiskLevel | undefined,
      priority: text('priority') as RiskLevel | undefined,
      status: text('status') as FindingStatus | undefined,
      owasp: text('owasp'),
      openOnly: form.get('openOnly') === 'on',
      page: 1,
    });
  }

  protected resetFilters(): void {
    this.navigate(DEFAULT_FILTER);
  }

  protected sortBy(key: FindingSort): void {
    const f = this.filter();
    const descending = f.sort === key ? !f.descending : key !== 'Title' && key !== 'Application';
    this.navigate({ ...f, sort: key, descending, page: 1 });
  }

  protected goToPage(page: number): void {
    this.navigate({ ...this.filter(), page });
  }

  protected ariaSort(key: FindingSort | null): 'ascending' | 'descending' | null {
    const f = this.filter();
    return key && f.sort === key ? (f.descending ? 'descending' : 'ascending') : null;
  }

  private load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.findings(this.filter()).subscribe({
      next: (r) => {
        this.result.set(r);
        this.loading.set(false);
      },
      error: (e) => {
        this.error.set(problemMessage(e).message);
        this.loading.set(false);
      },
    });
  }

  private navigate(f: FindingFilter): void {
    const queryParams: Params = {};
    for (const [k, v] of Object.entries(f)) {
      if (v !== undefined && v !== null && v !== '' && (DEFAULT_FILTER as unknown as Record<string, unknown>)[k] !== v) {
        queryParams[k] = v;
      }
    }
    if (f.openOnly === false) queryParams['openOnly'] = false;
    this.router.navigate([], { queryParams });
  }

  private fromParams(p: Params): FindingFilter {
    const num = (k: string) => (p[k] !== undefined && p[k] !== '' ? Number(p[k]) : undefined);
    return {
      search: p['search'],
      applicationId: num('applicationId'),
      scannerId: num('scannerId'),
      severity: p['severity'],
      priority: p['priority'],
      status: p['status'],
      owasp: p['owasp'],
      openOnly: p['openOnly'] === undefined ? DEFAULT_FILTER.openOnly : p['openOnly'] === 'true' || p['openOnly'] === true,
      sort: (p['sort'] as FindingSort) ?? DEFAULT_FILTER.sort,
      descending: p['descending'] === undefined ? DEFAULT_FILTER.descending : p['descending'] === 'true' || p['descending'] === true,
      page: num('page') ?? 1,
      pageSize: num('pageSize') ?? DEFAULT_FILTER.pageSize,
    };
  }
}
