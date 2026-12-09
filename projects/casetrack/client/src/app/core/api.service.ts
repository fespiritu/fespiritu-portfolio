import { HttpClient, HttpErrorResponse, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { RuntimeConfig } from './runtime-config';
import {
  ApplicationDetail,
  ApplicationFilter,
  CaseAgingReport,
  CaseAgingRow,
  Lookups,
  ProblemDetails,
  SearchResult,
  StatusChange,
} from './models';

/** Name written to the status history. A real deployment would use the signed-in user. */
export const CASEWORKER = 'Demo caseworker';

/** Typed access to the CaseTrack API. In demo mode the same calls are answered in the browser. */
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(RuntimeConfig);

  private url(path: string): string {
    return `${this.config.apiBaseUrl}${path}`;
  }

  lookups(): Observable<Lookups> {
    return this.http.get<Lookups>(this.url('/api/lookups'));
  }

  search(filter: ApplicationFilter): Observable<SearchResult> {
    return this.http.get<SearchResult>(this.url('/api/applications'), { params: toParams(filter) });
  }

  application(id: number): Observable<ApplicationDetail> {
    return this.http.get<ApplicationDetail>(this.url(`/api/applications/${id}`));
  }

  changeStatus(id: number, change: StatusChange): Observable<ApplicationDetail> {
    return this.http.put<ApplicationDetail>(this.url(`/api/applications/${id}/status`), change, {
      headers: new HttpHeaders({ 'X-Caseworker': CASEWORKER }),
    });
  }

  /** Demo only: bumps the stored row version, as if another caseworker had saved the application. */
  simulateOtherEdit(id: number): Observable<unknown> {
    return this.http.post(this.url(`/api/demo/applications/${id}/touch`), {});
  }

  caseAging(office: string, from: string, to: string): Observable<CaseAgingReport> {
    const params = new HttpParams().set('office', office).set('from', from).set('to', to);
    return this.http
      .get<CaseAgingRow[]>(this.url('/api/reports/case-aging'), { params, observe: 'response' })
      .pipe(
        map((r) => ({
          rows: r.body ?? [],
          office,
          // The demo backend reports the range its snapshot covers; the API answers the one asked for.
          from: r.headers.get('X-Report-From') ?? from,
          to: r.headers.get('X-Report-To') ?? to,
        })),
      );
  }

  /** The SSRS-rendered PDF, as a file. 503 when no report server is configured. */
  caseAgingPdf(office: string, from: string, to: string): Observable<Blob> {
    const params = new HttpParams().set('office', office).set('from', from).set('to', to);
    return this.http.get(this.url('/api/reports/case-aging.pdf'), { params, responseType: 'blob' });
  }
}

function toParams(filter: object): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(filter)) {
    if (value !== undefined && value !== null && value !== '') {
      params = params.set(key, String(value));
    }
  }
  return params;
}

export interface Problem {
  status: number;
  title: string;
  message: string;
  fields: Record<string, string[]>;
}

/** Turns an HTTP error (RFC 7807 problem details) into text a person can act on. */
export async function readProblem(error: unknown): Promise<Problem> {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) {
      return { status: 0, title: 'Offline', message: 'The CaseTrack API could not be reached. Check that it is running.', fields: {} };
    }
    let body: unknown = error.error;
    if (body instanceof Blob) {
      try {
        body = JSON.parse(await body.text());
      } catch {
        body = {};
      }
    }
    const problem = (body ?? {}) as ProblemDetails;
    return {
      status: error.status,
      title: problem.title ?? '',
      message: problem.detail ?? problem.title ?? `Request failed (${error.status}).`,
      fields: problem.errors ?? {},
    };
  }
  return { status: -1, title: '', message: 'Something went wrong.', fields: {} };
}
