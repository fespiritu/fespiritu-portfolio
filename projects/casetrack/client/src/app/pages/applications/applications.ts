import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Params, Router, RouterLink } from '@angular/router';
import { ApiService, readProblem } from '../../core/api.service';
import { ApplicationFilter, ApplicationSort, Lookups, SORTS, SearchResult } from '../../core/models';

const DEFAULT_FILTER: ApplicationFilter = { sort: 'SubmittedOn', descending: true, page: 1, pageSize: 25 };

interface Column {
  key: ApplicationSort | null;
  label: string;
  numeric?: boolean;
}

@Component({
  selector: 'app-applications',
  imports: [RouterLink, DatePipe],
  templateUrl: './applications.html',
  styleUrl: './applications.scss',
})
export class ApplicationsPage {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  protected readonly columns: Column[] = [
    { key: 'CaseNumber', label: 'Case number' },
    { key: 'Applicant', label: 'Applicant' },
    { key: 'Program', label: 'Program' },
    { key: 'Office', label: 'Office' },
    { key: 'Status', label: 'Status' },
    { key: 'SubmittedOn', label: 'Submitted' },
    { key: 'DaysOpen', label: 'Days open', numeric: true },
    { key: null, label: 'Due' },
  ];

  protected readonly filter = signal<ApplicationFilter>(DEFAULT_FILTER);
  protected readonly result = signal<SearchResult | null>(null);
  protected readonly lookups = signal<Lookups | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  /** Announced politely after every load, so screen reader users hear the effect of a filter, sort or page change. */
  protected readonly summary = computed(() => {
    const r = this.result();
    if (!r) return '';
    if (r.totalCount === 0) return 'No applications match these filters.';
    const first = (r.page - 1) * r.pageSize + 1;
    const last = Math.min(r.page * r.pageSize, r.totalCount);
    const f = this.filter();
    const sort = this.columns.find((c) => c.key === f.sort)?.label ?? f.sort;
    return `Showing ${first} to ${last} of ${r.totalCount.toLocaleString('en-US')} applications, sorted by ${sort} ${f.descending ? 'descending' : 'ascending'}.`;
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
    this.navigate({
      ...this.filter(),
      search: text('search'),
      office: text('office'),
      program: text('program'),
      status: text('status'),
      submittedFrom: text('submittedFrom'),
      submittedTo: text('submittedTo'),
      overdueOnly: form.get('overdueOnly') === 'on' || undefined,
      page: 1,
    });
  }

  protected resetFilters(form: HTMLFormElement): void {
    form.reset();
    this.navigate(DEFAULT_FILTER);
  }

  protected sortBy(key: ApplicationSort): void {
    const f = this.filter();
    // Text columns start A to Z; dates and day counts start with the newest / longest open.
    const descending = f.sort === key ? !f.descending : key === 'SubmittedOn' || key === 'DaysOpen';
    this.navigate({ ...f, sort: key, descending, page: 1 });
  }

  protected goToPage(page: number): void {
    this.navigate({ ...this.filter(), page });
  }

  /** aria-sort only on the sorted column (ARIA authoring practice); other headers have none. */
  protected ariaSort(key: ApplicationSort | null): 'ascending' | 'descending' | null {
    const f = this.filter();
    return key && f.sort === key ? (f.descending ? 'descending' : 'ascending') : null;
  }

  private load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.search(this.filter()).subscribe({
      next: (r) => {
        this.result.set(r);
        this.loading.set(false);
      },
      error: async (e) => {
        const p = await readProblem(e);
        const fields = Object.values(p.fields).flat();
        this.error.set(fields.length ? fields.join(' ') : p.message);
        this.result.set(null);
        this.loading.set(false);
      },
    });
  }

  private navigate(f: ApplicationFilter): void {
    const queryParams: Params = {};
    for (const [k, v] of Object.entries(f)) {
      if (v !== undefined && v !== null && v !== '' && (DEFAULT_FILTER as unknown as Record<string, unknown>)[k] !== v) {
        queryParams[k] = v;
      }
    }
    this.router.navigate([], { queryParams });
  }

  private fromParams(p: Params): ApplicationFilter {
    const num = (k: string) => (p[k] !== undefined && p[k] !== '' ? Number(p[k]) : undefined);
    const sort = SORTS.includes(p['sort']) ? (p['sort'] as ApplicationSort) : DEFAULT_FILTER.sort;
    return {
      search: p['search'],
      office: p['office'],
      program: p['program'],
      status: p['status'],
      submittedFrom: p['submittedFrom'],
      submittedTo: p['submittedTo'],
      overdueOnly: p['overdueOnly'] === 'true' || p['overdueOnly'] === true || undefined,
      sort,
      descending: p['descending'] === undefined ? DEFAULT_FILTER.descending : p['descending'] === 'true' || p['descending'] === true,
      page: Math.max(1, num('page') ?? 1),
      pageSize: Math.min(100, Math.max(1, num('pageSize') ?? DEFAULT_FILTER.pageSize)),
    };
  }
}
