import { HttpErrorResponse, HttpHeaders, HttpInterceptorFn, HttpRequest, HttpResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { Observable, defer, from } from 'rxjs';
import { RuntimeConfig } from './runtime-config';
import {
  ApplicationDetail,
  ApplicationRow,
  ApplicationSort,
  CaseAgingRow,
  Lookups,
  NextStatus,
  SORTS,
  StatusChange,
  isoDate,
} from './models';

/**
 * Demo mode for the public site, where there is no API or database.
 * Answers the same endpoints in the browser from demo-data.json, a snapshot exported from the real
 * API (scripts/export-demo-data.mjs). The rules mirror the stored procedures in
 * database/migrations/0006_app_procedures.sql, which stay the source of truth:
 *  - search: last name or case number prefix, filters, allow-listed sort, paging;
 *  - status change: only moves listed in app.StatusTransition (409), a note of at least
 *    10 characters where the move requires one (422), optimistic concurrency on the row version (409).
 * Changes live in memory and reset when the page reloads.
 */
interface DemoData {
  exportedAt: string;
  lookups: Lookups;
  applications: ApplicationDetail[];
  caseAging: { from: string; to: string; byOffice: Record<string, CaseAgingRow[]> };
}

interface DemoState extends DemoData {
  /** From-status → allowed moves, as listed by the exported applications (app.StatusTransition). */
  transitions: Map<string, NextStatus[]>;
  today: string;
}

const DAY = 86_400_000;
let state: Promise<DemoState> | null = null;
let rowVersionCounter = 1;

/** Moves an ISO date or date-time by whole days, keeping the time part. */
function shiftDays(iso: string, days: number): string {
  const [date, time] = iso.split('T');
  const [y, m, d] = date.split('-').map(Number);
  const moved = new Date(Date.UTC(y, m - 1, d) + days * DAY);
  const out = moved.toISOString().slice(0, 10);
  return time === undefined ? out : `${out}T${time}`;
}

function daysBetween(fromIso: string, toIso: string): number {
  const utc = (iso: string) => {
    const [y, m, d] = iso.slice(0, 10).split('-').map(Number);
    return Date.UTC(y, m - 1, d);
  };
  return Math.round((utc(toIso) - utc(fromIso)) / DAY);
}

function loadState(baseHref: string): Promise<DemoState> {
  state ??= fetch(new URL('demo-data.json', baseHref)).then(async (r) => {
    const data = (await r.json()) as DemoData;
    const today = isoDate(new Date());
    // Shift every date so the snapshot looks as fresh today as on the day it was exported.
    // Dates of birth are not shifted: they arrive masked (1900-01-01) by Dynamic Data Masking.
    const shift = daysBetween(data.exportedAt, today);
    const move = (iso: string | null) => (iso ? shiftDays(iso, shift) : iso);
    const transitions = new Map<string, NextStatus[]>();
    for (const a of data.applications) {
      a.submittedOn = move(a.submittedOn)!;
      a.decidedOn = move(a.decidedOn);
      a.dueOn = move(a.dueOn)!;
      a.history.forEach((h) => (h.changedAt = move(h.changedAt)!));
      transitions.set(a.statusCode, a.nextStatuses);
    }
    data.caseAging.from = move(data.caseAging.from)!;
    data.caseAging.to = move(data.caseAging.to)!;
    return { ...data, transitions, today };
  });
  return state;
}

export const demoBackendInterceptor: HttpInterceptorFn = (req, next) => {
  if (!inject(RuntimeConfig).demo) {
    return next(req);
  }
  return defer(() => from(loadState(document.baseURI))).pipe(
    (source) =>
      new Observable<HttpResponse<unknown>>((subscriber) => {
        source.subscribe({
          next: (data) => {
            try {
              const result = route(req, data);
              subscriber.next(
                result instanceof HttpResponse ? result : new HttpResponse({ status: 200, body: structuredClone(result), url: req.url }),
              );
              subscriber.complete();
            } catch (e) {
              subscriber.error(e);
            }
          },
          error: (e) => subscriber.error(e),
        });
      }),
  );
};

function problem(status: number, title: string, detail?: string, errors?: Record<string, string[]>): never {
  throw new HttpErrorResponse({ status, statusText: title, error: { status, title, detail, errors } });
}

function validationProblem(errors: Record<string, string[]>): never {
  problem(400, 'One or more validation errors occurred.', undefined, errors);
}

function route(req: HttpRequest<unknown>, data: DemoState): unknown {
  const path = new URL(req.urlWithParams, location.href).pathname.replace(/^.*\/api\//, '/api/');

  if (req.method === 'GET' && path === '/api/lookups') return data.lookups;
  if (req.method === 'GET' && path === '/api/applications') return search(req, data);
  if (req.method === 'GET' && path === '/api/reports/case-aging') return caseAging(req, data);
  if (req.method === 'GET' && path === '/api/reports/case-aging.pdf') {
    problem(503, 'Report server not configured', 'The PDF is rendered by SQL Server Reporting Services, which runs with the full local stack, not on this static demo.');
  }

  const match = path.match(/^\/api\/(demo\/)?applications\/(\d+)(?:\/([a-z]+))?$/);
  if (match) {
    const app = data.applications.find((a) => a.applicationId === Number(match[2]));
    if (!app) problem(404, 'Not Found');
    if (req.method === 'GET' && !match[1] && !match[3]) return app;
    if (req.method === 'PUT' && !match[1] && match[3] === 'status') {
      return changeStatus(app, req.body as StatusChange, req.headers.get('X-Caseworker') ?? 'demo-caseworker', data);
    }
    if (req.method === 'POST' && match[1] && match[3] === 'touch') {
      app.rowVersion = newRowVersion();
      return { rowVersion: app.rowVersion };
    }
  }

  problem(404, 'Not Found', `No demo handler for ${req.method} ${path}.`);
}

function toRow(a: ApplicationDetail, today: string): ApplicationRow {
  return {
    applicationId: a.applicationId,
    caseNumber: a.caseNumber,
    applicantName: `${a.lastName}, ${a.firstName}`,
    programCode: a.programCode,
    programName: a.programName,
    officeCode: a.officeCode,
    officeName: a.officeName,
    statusCode: a.statusCode,
    statusName: a.statusName,
    submittedOn: a.submittedOn,
    decidedOn: a.decidedOn,
    daysOpen: daysBetween(a.submittedOn, a.decidedOn ?? today),
    dueOn: a.dueOn,
    isOverdue: !a.isFinal && a.dueOn.slice(0, 10) < today,
    caseworkerName: a.caseworkerName,
  };
}

function search(req: HttpRequest<unknown>, data: DemoState) {
  const p = req.params;
  const text = (k: string) => p.get(k)?.trim() || undefined;
  const page = Number(p.get('page') ?? 1);
  const pageSize = Number(p.get('pageSize') ?? 25);
  const sort = (text('sort') ?? 'SubmittedOn') as ApplicationSort;
  const desc = (p.get('descending') ?? 'true') === 'true';
  const query = text('search');
  const from = text('submittedFrom');
  const to = text('submittedTo');

  // Same rules as Validation.Search in the API.
  const errors: Record<string, string[]> = {};
  if (query && query.length > 50) errors['search'] = ['Search text can be at most 50 characters.'];
  if (text('office') && !/^[A-Za-z]{3}$/.test(text('office')!)) errors['office'] = ['Office must be a 3-letter office code.'];
  if (!SORTS.includes(sort)) errors['sort'] = [`Sort must be one of: ${SORTS.join(', ')}.`];
  if (page < 1) errors['page'] = ['Page must be 1 or more.'];
  if (pageSize < 1 || pageSize > 100) errors['pageSize'] = ['Page size must be between 1 and 100.'];
  if (from && to && from > to) errors['submittedFrom'] = ['The start date must be on or before the end date.'];
  if (Object.keys(errors).length) validationProblem(errors);

  // Prefix search, as the procedure does: case number when it starts with CT-, otherwise last name.
  const prefix = query?.toLowerCase();
  const byCase = prefix?.startsWith('ct-');
  const statusOrder = new Map(data.lookups.statuses.map((s, i) => [s.statusCode, i]));

  let rows = data.applications
    .filter((a) => {
      const day = a.submittedOn.slice(0, 10);
      return (
        (!prefix || (byCase ? a.caseNumber.toLowerCase() : a.lastName.toLowerCase()).startsWith(prefix)) &&
        (!text('office') || a.officeCode === text('office')!.toUpperCase()) &&
        (!text('program') || a.programCode === text('program')) &&
        (!text('status') || a.statusCode === text('status')) &&
        (!from || day >= from) &&
        (!to || day <= to)
      );
    })
    .map((a) => toRow(a, data.today))
    .filter((r) => p.get('overdueOnly') !== 'true' || r.isOverdue);

  const key = (r: ApplicationRow): string | number => {
    switch (sort) {
      case 'CaseNumber': return r.caseNumber;
      case 'Applicant': return r.applicantName.toLowerCase();
      case 'Program': return r.programCode;
      case 'Office': return r.officeName;
      case 'Status': return statusOrder.get(r.statusCode) ?? 99;
      case 'DaysOpen': return -daysBetween('2000-01-01', r.submittedOn); // older = more days open
      default: return r.submittedOn;
    }
  };
  rows = [...rows].sort((a, b) => {
    const ka = key(a), kb = key(b);
    const c = ka < kb ? -1 : ka > kb ? 1 : a.applicationId - b.applicationId;
    return desc ? -c : c;
  });

  return {
    items: rows.slice((page - 1) * pageSize, page * pageSize),
    totalCount: rows.length,
    page,
    pageSize,
    totalPages: Math.ceil(rows.length / pageSize),
  };
}

function newRowVersion(): string {
  // An 8-byte rowversion, base64-encoded like SQL Server's.
  const bytes = new Uint8Array(8);
  new DataView(bytes.buffer).setUint32(4, 0x7f000000 + rowVersionCounter++);
  return btoa(String.fromCharCode(...bytes));
}

function changeStatus(app: ApplicationDetail, change: StatusChange, caseworker: string, data: DemoState): ApplicationDetail {
  const errors: Record<string, string[]> = {};
  if (!change?.toStatus?.trim()) errors['toStatus'] = ['Choose the new status.'];
  if ((change?.note?.length ?? 0) > 500) errors['note'] = ['The note can be at most 500 characters.'];
  if (!change?.rowVersion) errors['rowVersion'] = ['Reload the application and try again.'];
  if (Object.keys(errors).length) validationProblem(errors);

  if (change.rowVersion !== app.rowVersion) {
    problem(409, 'Changed by someone else', 'This application was changed by someone else. Reload it and try again.');
  }
  const move = (data.transitions.get(app.statusCode) ?? []).find((t) => t.statusCode === change.toStatus);
  if (!move) {
    problem(409, 'Status change not allowed', `An application cannot move from ${app.statusCode} to ${change.toStatus}.`);
  }
  const note = change.note?.trim() ?? '';
  if (move.requiresNote && note.length < 10) {
    problem(422, 'A note is required', 'This change needs a note of at least 10 characters explaining the reason.');
  }

  const target = data.lookups.statuses.find((s) => s.statusCode === move.statusCode)!;
  app.history.push({
    fromStatus: app.statusCode,
    toStatus: target.statusCode,
    changedAt: new Date().toISOString().slice(0, 19),
    changedBy: caseworker,
    note: note || null,
  });
  app.statusCode = target.statusCode;
  app.statusName = target.name;
  app.isFinal = target.isFinal;
  app.decidedOn = target.isFinal ? `${data.today}T00:00:00` : null;
  app.nextStatuses = data.transitions.get(target.statusCode) ?? [];
  app.rowVersion = newRowVersion();
  return app;
}

function caseAging(req: HttpRequest<unknown>, data: DemoState): HttpResponse<CaseAgingRow[]> {
  const office = (req.params.get('office') ?? 'ALL').trim().toUpperCase() || 'ALL';
  const to = req.params.get('to') || data.today;
  const from = req.params.get('from') || shiftDays(to, -90);

  const errors: Record<string, string[]> = {};
  if (office !== 'ALL' && !/^[A-Z]{3}$/.test(office)) errors['office'] = ['Office must be ALL or a 3-letter office code.'];
  if (from > to) errors['from'] = ['The start date must be on or before the end date.'];
  if (daysBetween(from, to) > 366) errors['to'] = ['The date range can be at most one year.'];
  if (Object.keys(errors).length) validationProblem(errors);

  const rows = data.caseAging.byOffice[office];
  if (!rows) problem(400, 'Invalid request', 'Unknown office.');
  // The snapshot holds one date range; it is returned for any request, with the range it really covers.
  return new HttpResponse({
    status: 200,
    body: structuredClone(rows),
    headers: new HttpHeaders({ 'X-Report-From': data.caseAging.from, 'X-Report-To': data.caseAging.to }),
  });
}
