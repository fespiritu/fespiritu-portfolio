import { HttpErrorResponse, HttpInterceptorFn, HttpRequest, HttpResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { Observable, defer, from, of, throwError } from 'rxjs';
import { RuntimeConfig } from './runtime-config';
import {
  CountByLabel,
  DashboardMetrics,
  FindingDetail,
  FindingListItem,
  FindingStatus,
  ImportSummary,
  Lookups,
  RiskLevel,
  RiskPolicy,
  STATUS_LABEL,
  Ticket,
} from './models';

/**
 * Demo mode for the public site, where there is no API or database.
 * Answers the same endpoints in the browser from demo-data.json, a snapshot exported from the
 * real API (scripts/export-demo-data.mjs). The workflow rules mirror AppSec.Domain.TriageWorkflow;
 * the C# domain stays the source of truth and is what the tests cover.
 */
interface DemoData {
  lookups: Lookups;
  policy: RiskPolicy;
  findings: FindingDetail[];
  exportedAt: string;
}

const NEXT: Record<FindingStatus, FindingStatus[]> = {
  New: ['Validated', 'FalsePositive'],
  Validated: ['Assigned', 'FalsePositive'],
  Assigned: ['RemediationInProgress'],
  RemediationInProgress: ['Closed'],
  FalsePositive: ['New'],
  Closed: ['Validated'],
};

const LEVEL_ORDER: Record<RiskLevel, number> = { None: 0, Low: 1, Medium: 2, High: 3, Critical: 4 };
const STATUS_ORDER: Record<FindingStatus, number> = { New: 0, Validated: 1, FalsePositive: 2, Assigned: 3, RemediationInProgress: 4, Closed: 5 };
const MIN_TEXT = 20;

let state: Promise<DemoData> | null = null;

function loadState(): Promise<DemoData> {
  state ??= fetch('demo-data.json').then(async (r) => {
    const data = (await r.json()) as DemoData;
    // Shift every date so the snapshot looks as fresh today as on the day it was exported.
    const shift = Date.now() - new Date(data.exportedAt).getTime();
    const move = (iso: string | null) => (iso ? new Date(new Date(iso).getTime() + shift).toISOString() : iso);
    for (const f of data.findings) {
      f.summary.firstSeen = move(f.summary.firstSeen)!;
      f.summary.slaDueDate = move(f.summary.slaDueDate)!;
      f.lastSeen = move(f.lastSeen)!;
      f.closedAt = move(f.closedAt);
      f.history.forEach((h) => (h.at = move(h.at)!));
      f.sources.forEach((s) => {
        s.firstReported = move(s.firstReported)!;
        s.lastReported = move(s.lastReported)!;
      });
    }
    return data;
  });
  return state;
}

export const demoBackendInterceptor: HttpInterceptorFn = (req, next) => {
  if (!inject(RuntimeConfig).demo) {
    return next(req);
  }
  return defer(() => from(loadState())).pipe((source) =>
    new Observable<HttpResponse<unknown>>((subscriber) => {
      source.subscribe({
        next: (data) => {
          try {
            subscriber.next(new HttpResponse({ status: 200, body: route(req, data) }));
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

function problem(status: number, title: string, detail: string, errors?: Record<string, string[]>): never {
  throw new HttpErrorResponse({ status, statusText: title, error: { status, title, detail, errors } });
}

function route(req: HttpRequest<unknown>, data: DemoData): unknown {
  const path = new URL(req.urlWithParams, location.href).pathname.replace(/^.*\/api\//, '/api/');
  const actor = req.headers.get('X-Analyst') ?? 'analyst@demo.local';

  if (req.method === 'GET' && path === '/api/lookups') return data.lookups;
  if (req.method === 'GET' && path === '/api/risk-policy') return data.policy;
  if (req.method === 'GET' && path === '/api/dashboard') return metrics(data);
  if (req.method === 'GET' && path === '/api/findings') return list(req, data);

  const match = path.match(/^\/api\/findings\/(\d+)(?:\/([a-z-]+))?$/);
  if (match) {
    const finding = data.findings.find((f) => f.summary.id === Number(match[1]));
    if (!finding) problem(404, 'Not found', `Finding ${match[1]} was not found.`);
    if (req.method === 'GET' && !match[2]) return finding;
    if (req.method === 'POST' && match[2] === 'ticket') return ticket(finding, data);
    if (req.method === 'POST' && match[2]) return act(finding, match[2], req.body as Record<string, unknown>, actor, data);
  }

  if (req.method === 'POST' && path === '/api/imports/sarif') {
    return importSarif(req, data);
  }

  problem(404, 'Not found', `No demo handler for ${req.method} ${path}.`);
}

function list(req: HttpRequest<unknown>, data: DemoData) {
  const p = req.params;
  const page = Number(p.get('page') ?? 1);
  const pageSize = Number(p.get('pageSize') ?? 25);
  const search = p.get('search')?.toLowerCase();
  const sort = p.get('sort') ?? 'Priority';
  const desc = (p.get('descending') ?? 'true') === 'true';
  const scanner = p.get('scannerId') ? data.lookups.scanners.find((s) => s.id === Number(p.get('scannerId')))?.name : undefined;
  const app = p.get('applicationId') ? data.lookups.applications.find((a) => a.id === Number(p.get('applicationId')))?.name : undefined;

  let rows = data.findings.filter((f) => {
    const s = f.summary;
    return (
      (!search || s.title.toLowerCase().includes(search) || f.location.toLowerCase().includes(search) || f.ruleId.toLowerCase().includes(search)) &&
      (!app || s.application === app) &&
      (!scanner || f.sources.some((src) => src.scanner === scanner)) &&
      (!p.get('severity') || s.severity === p.get('severity')) &&
      (!p.get('priority') || s.priority === p.get('priority')) &&
      (!p.get('status') || s.status === p.get('status')) &&
      (p.get('openOnly') !== 'true' || (s.status !== 'Closed' && s.status !== 'FalsePositive')) &&
      (!p.get('owasp') || s.owasp2021 === p.get('owasp') || s.owasp2025 === p.get('owasp'))
    );
  });

  const key = (f: FindingDetail): number | string => {
    const s = f.summary;
    switch (sort) {
      case 'Severity': return LEVEL_ORDER[s.severity] * 100 + s.cvssScore;
      case 'Cvss': return s.cvssScore;
      case 'FirstSeen': return s.firstSeen;
      case 'Status': return STATUS_ORDER[s.status];
      case 'Application': return s.application;
      case 'Title': return s.title;
      default: return LEVEL_ORDER[s.priority] * 1000 + s.priorityScore; // level first, as the API sorts
    }
  };
  rows = [...rows].sort((a, b) => {
    const ka = key(a), kb = key(b);
    const c = ka < kb ? -1 : ka > kb ? 1 : a.summary.id - b.summary.id;
    return desc ? -c : c;
  });

  const total = rows.length;
  return {
    items: rows.slice((page - 1) * pageSize, page * pageSize).map((f) => f.summary),
    page,
    pageSize,
    totalCount: total,
    totalPages: Math.ceil(total / pageSize),
  };
}

function act(f: FindingDetail, action: string, body: Record<string, unknown>, actor: string, data: DemoData): FindingDetail {
  const target: Record<string, FindingStatus> = {
    validate: 'Validated',
    'false-positive': 'FalsePositive',
    assign: 'Assigned',
    'start-remediation': 'RemediationInProgress',
    close: 'Closed',
    reopen: f.summary.status === 'FalsePositive' ? 'New' : 'Validated',
  };
  const to = target[action];
  const from = f.summary.status;
  const text = String(body['justification'] ?? body['evidence'] ?? body['reason'] ?? body['note'] ?? '').trim();

  if (action === 'reopen' && from !== 'Closed' && from !== 'FalsePositive') {
    problem(422, 'Business rule not met', `Only Closed or False Positive findings can be reopened; this one is ${from}.`);
  }
  if (!to || !NEXT[from].includes(to)) {
    problem(409, 'Status change not allowed', `A finding cannot move from ${from} to ${to}. Allowed next: ${NEXT[from].join(', ')}.`);
  }
  if (['false-positive', 'close', 'reopen'].includes(action) && text.length < MIN_TEXT) {
    const field = action === 'false-positive' ? 'justification' : action === 'close' ? 'evidence' : 'reason';
    problem(400, 'Invalid request', 'One or more fields need attention.', { [field]: [`Enter at least ${MIN_TEXT} characters.`] });
  }

  const now = new Date().toISOString();
  let note = text || 'Recorded in demo mode.';
  if (action === 'assign') {
    const team = data.lookups.teams.find((t) => t.id === Number(body['teamId']));
    if (!team) problem(404, 'Not found', `Team ${body['teamId']} was not found.`);
    f.summary.assignedTeam = team.name;
    note = `Assigned to ${team.name}.`;
  }
  if (action === 'false-positive') f.summary.assignedTeam = null;
  if (action === 'close') {
    f.closedAt = now;
    note = `Verified by ${body['method']}: ${text}`;
  }
  if (action === 'reopen') f.closedAt = null;

  f.history.push({ from, to, actor, at: now, note });
  f.summary.status = to;
  f.nextStatuses = NEXT[to];
  f.summary.slaBreached = isOpen(to) && new Date(f.summary.slaDueDate) < new Date();
  return structuredClone(f);
}

function ticket(f: FindingDetail, data: DemoData): Ticket {
  const s = f.summary;
  if (!['Validated', 'Assigned', 'RemediationInProgress'].includes(s.status)) {
    problem(422, 'Business rule not met', `Tickets are raised for validated findings; this one is ${s.status}. Validate it first.`);
  }
  f.ticketId ??= `WI-${10000 + s.id}`;
  const team = s.assignedTeam ?? 'Owning team';
  const days = slaDays(s.priority, data.policy);
  const md = [
    `## [${s.priority}] ${s.title} in ${s.application} (${s.key})`,
    '',
    `**Ticket:** ${f.ticketId}  `,
    `**Team:** ${team}  `,
    `**Fix by:** ${s.slaDueDate.slice(0, 10)} (${days}-day SLA for ${s.priority})  `,
    `**Severity / priority:** ${s.severity} (CVSS ${s.cvssScore.toFixed(1)}) / ${s.priority} (score ${s.priorityScore})  `,
    `**Weakness:** CWE-${s.cwe} · ${s.owasp2021} · ${s.owasp2025}  `,
    `**Where:** \`${f.location}\`  `,
    `**Reported by:** ${f.sources.map((x) => x.scanner).join(', ')}, first seen ${s.firstSeen.slice(0, 10)}`,
    '',
    '### What is wrong',
    f.description,
    '',
    '### How to fix',
    f.remediation,
    '',
    '### How we will verify',
    "After your fix is deployed, the security team rescans. The ticket closes when the scan no longer reports this finding's fingerprint.",
    '',
    `Reference: https://cwe.mitre.org/data/definitions/${s.cwe}.html`,
  ].join('\n');
  return {
    ticketId: f.ticketId,
    findingKey: s.key,
    title: `[${s.priority}] ${s.title} in ${s.application}`,
    assignedTeam: team,
    priority: s.priority,
    severity: s.severity,
    dueDate: s.slaDueDate,
    tags: ['security', `CWE-${s.cwe}`, s.owasp2025, `priority-${s.priority.toLowerCase()}`],
    markdown: md,
  };
}

function metrics(data: DemoData): DashboardMetrics {
  const all = data.findings.map((f) => f);
  const now = Date.now();
  const since = now - 90 * 86_400_000;
  const open = all.filter((f) => isOpen(f.summary.status));
  const closedRecent = all.filter((f) => f.summary.status === 'Closed' && f.closedAt && new Date(f.closedAt).getTime() >= since);
  const days = (f: FindingDetail) => (new Date(f.closedAt!).getTime() - new Date(f.summary.firstSeen).getTime()) / 86_400_000;
  const mean = (xs: number[]) => (xs.length ? Math.round((xs.reduce((a, b) => a + b, 0) / xs.length) * 10) / 10 : null);
  const levels: RiskLevel[] = ['Critical', 'High', 'Medium', 'Low'];
  const countBy = (rows: FindingDetail[], key: (f: FindingDetail) => string, order?: string[]): CountByLabel[] => {
    const m = new Map<string, number>();
    order?.forEach((o) => m.set(o, 0));
    rows.forEach((f) => m.set(key(f), (m.get(key(f)) ?? 0) + 1));
    const out = [...m].map(([label, count]) => ({ label, count }));
    return order ? out : out.sort((a, b) => b.count - a.count || a.label.localeCompare(b.label));
  };
  const age = (f: FindingDetail) => (now - new Date(f.summary.firstSeen).getTime()) / 86_400_000;
  const buckets = ['0–7 days', '8–30 days', '31–90 days', '91–180 days', 'Over 180 days'];

  return {
    totalFindings: all.length,
    criticalFindings: open.filter((f) => f.summary.priority === 'Critical').length,
    openFindings: open.length,
    falsePositives: all.filter((f) => f.summary.status === 'FalsePositive').length,
    slaBreaches: open.filter((f) => new Date(f.summary.slaDueDate).getTime() < now).length,
    meanTimeToRemediateDays: mean(closedRecent.map(days)),
    closedLast90Days: closedRecent.length,
    bySeverity: countBy(all, (f) => f.summary.severity, levels).filter((r) => levels.includes(r.label as RiskLevel)),
    byPriority: countBy(open, (f) => f.summary.priority, levels).filter((r) => levels.includes(r.label as RiskLevel)),
    byStatus: countBy(all, (f) => f.summary.status, Object.keys(STATUS_LABEL)),
    byOwasp2021: countBy(all.filter((f) => f.summary.status !== 'FalsePositive'), (f) => f.summary.owasp2021),
    byOwasp2025: countBy(all.filter((f) => f.summary.status !== 'FalsePositive'), (f) => f.summary.owasp2025),
    openAging: countBy(open, (f) => {
      const a = age(f);
      return a <= 7 ? buckets[0] : a <= 30 ? buckets[1] : a <= 90 ? buckets[2] : a <= 180 ? buckets[3] : buckets[4];
    }, buckets),
    mttrBySeverity: levels
      .map((l) => {
        const rows = closedRecent.filter((f) => f.summary.severity === l);
        return { severity: l, closedCount: rows.length, meanDays: mean(rows.map(days)) };
      })
      .filter((r) => r.closedCount > 0),
    asOf: new Date().toISOString(),
  };
}

function importSarif(req: HttpRequest<unknown>, data: DemoData): Observable<ImportSummary> | ImportSummary {
  // In demo mode the bundled scans were already imported into the snapshot by the real API,
  // so a re-import is a merge: report it the way the server would, without changing data.
  const file = (req.body as FormData).get('file') as File;
  return {
    tools: file?.name ?? 'upload',
    resultsRead: 0,
    created: 0,
    merged: 0,
    reopened: 0,
    verifiedClosed: 0,
    skipped: [
      'Demo mode: imports are processed by the ASP.NET Core API, which is not running on this static site.',
      'The real scans of this repository are already included: filter the Findings list by a real scanner such as Semgrep or gitleaks.',
    ],
  };
}

function isOpen(s: FindingStatus): boolean {
  return s !== 'Closed' && s !== 'FalsePositive';
}

function slaDays(p: RiskLevel, policy: RiskPolicy): number {
  return p === 'Critical' ? policy.sla.criticalDays : p === 'High' ? policy.sla.highDays : p === 'Medium' ? policy.sla.mediumDays : policy.sla.lowDays;
}

export { of, throwError };
