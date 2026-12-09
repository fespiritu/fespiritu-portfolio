import { HttpClient, HttpErrorResponse, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { RuntimeConfig } from './runtime-config';
import {
  DashboardMetrics,
  FindingDetail,
  FindingFilter,
  FindingListItem,
  ImportSummary,
  Lookups,
  PagedResult,
  ProblemDetails,
  RiskPolicy,
  Ticket,
  VerificationMethod,
} from './models';

const ANALYST_KEY = 'appsec.analyst';

/** Typed access to the AppSec API. In demo mode the same calls are answered in the browser. */
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(RuntimeConfig);

  /** Name written to the audit trail for every triage action. */
  readonly analyst = signal(localStorage.getItem(ANALYST_KEY) ?? 'analyst@demo.local');

  setAnalyst(name: string): void {
    const clean = name.trim().slice(0, 100);
    if (clean) {
      this.analyst.set(clean);
      localStorage.setItem(ANALYST_KEY, clean);
    }
  }

  private url(path: string): string {
    return `${this.config.apiBaseUrl}${path}`;
  }

  private headers(): HttpHeaders {
    return new HttpHeaders({ 'X-Analyst': this.analyst() });
  }

  findings(filter: FindingFilter): Observable<PagedResult<FindingListItem>> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(filter)) {
      if (value !== undefined && value !== null && value !== '') {
        params = params.set(key, String(value));
      }
    }
    return this.http.get<PagedResult<FindingListItem>>(this.url('/api/findings'), { params });
  }

  finding(id: number): Observable<FindingDetail> {
    return this.http.get<FindingDetail>(this.url(`/api/findings/${id}`));
  }

  dashboard(): Observable<DashboardMetrics> {
    return this.http.get<DashboardMetrics>(this.url('/api/dashboard'));
  }

  lookups(): Observable<Lookups> {
    return this.http.get<Lookups>(this.url('/api/lookups'));
  }

  riskPolicy(): Observable<RiskPolicy> {
    return this.http.get<RiskPolicy>(this.url('/api/risk-policy'));
  }

  validate(id: number, note: string | null) {
    return this.post(id, 'validate', { note });
  }

  markFalsePositive(id: number, justification: string) {
    return this.post(id, 'false-positive', { justification });
  }

  assign(id: number, teamId: number) {
    return this.post(id, 'assign', { teamId });
  }

  startRemediation(id: number, note: string | null) {
    return this.post(id, 'start-remediation', { note });
  }

  close(id: number, method: VerificationMethod, evidence: string) {
    return this.post(id, 'close', { method, evidence });
  }

  reopen(id: number, reason: string) {
    return this.post(id, 'reopen', { reason });
  }

  ticket(id: number): Observable<Ticket> {
    return this.http.post<Ticket>(this.url(`/api/findings/${id}/ticket`), {}, { headers: this.headers() });
  }

  importSarif(applicationId: number, file: File): Observable<ImportSummary> {
    const body = new FormData();
    body.append('file', file, file.name);
    const params = new HttpParams().set('applicationId', applicationId);
    return this.http.post<ImportSummary>(this.url('/api/imports/sarif'), body, { params, headers: this.headers() });
  }

  private post(id: number, action: string, body: object): Observable<FindingDetail> {
    return this.http.post<FindingDetail>(this.url(`/api/findings/${id}/${action}`), body, { headers: this.headers() });
  }
}

/** Turns an HTTP error into text a person can act on, including per-field validation errors. */
export function problemMessage(error: unknown): { message: string; fields: Record<string, string[]> } {
  if (error instanceof HttpErrorResponse) {
    const problem = (error.error ?? {}) as ProblemDetails;
    if (error.status === 0) {
      return { message: 'The API could not be reached. Check that it is running.', fields: {} };
    }
    return {
      message: problem.detail ?? problem.title ?? `Request failed (${error.status}).`,
      fields: problem.errors ?? {},
    };
  }
  return { message: 'Something went wrong.', fields: {} };
}

export { firstValueFrom };
