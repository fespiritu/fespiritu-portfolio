// Mirrors the API's DTOs (AppSec.Application). Enums travel as strings.

export type RiskLevel = 'None' | 'Low' | 'Medium' | 'High' | 'Critical';

export type FindingStatus =
  | 'New'
  | 'Validated'
  | 'FalsePositive'
  | 'Assigned'
  | 'RemediationInProgress'
  | 'Closed';

export type VerificationMethod = 'Rescan' | 'Manual';

export type FindingSort =
  | 'Priority'
  | 'Severity'
  | 'Cvss'
  | 'FirstSeen'
  | 'Status'
  | 'Application'
  | 'Title';

export const STATUS_LABEL: Record<FindingStatus, string> = {
  New: 'New',
  Validated: 'Validated',
  FalsePositive: 'False positive',
  Assigned: 'Assigned',
  RemediationInProgress: 'Remediation in progress',
  Closed: 'Closed',
};

export const RISK_LEVELS: RiskLevel[] = ['Critical', 'High', 'Medium', 'Low'];
export const STATUSES = Object.keys(STATUS_LABEL) as FindingStatus[];

export interface FindingListItem {
  id: number;
  key: string;
  title: string;
  scanner: string;
  scannerCount: number;
  application: string;
  severity: RiskLevel;
  cvssScore: number;
  priority: RiskLevel;
  priorityScore: number;
  floorApplied: boolean;
  status: FindingStatus;
  assignedTeam: string | null;
  firstSeen: string;
  cwe: number;
  owasp2021: string;
  owasp2025: string;
  isRealScan: boolean;
  slaDueDate: string;
  slaBreached: boolean;
}

export interface RiskFactor {
  name: string;
  detail: string;
  points: number;
}

export interface RiskAssessment {
  score: number;
  priority: RiskLevel;
  severity: RiskLevel;
  factors: RiskFactor[];
  floorApplied: boolean;
  floorReason: string | null;
}

export interface FindingSource {
  scanner: string;
  scannerType: string;
  ruleId: string;
  location: string;
  firstReported: string;
  lastReported: string;
}

export interface FindingHistory {
  from: FindingStatus | null;
  to: FindingStatus;
  actor: string;
  at: string;
  note: string;
}

export interface FindingDetail {
  summary: FindingListItem;
  description: string;
  remediation: string;
  ruleId: string;
  cvssVector: string | null;
  exploitAvailable: boolean;
  knownExploited: boolean;
  internetFacing: boolean;
  sensitiveData: boolean;
  location: string;
  fingerprint: string;
  lastSeen: string;
  closedAt: string | null;
  ticketId: string | null;
  assessment: RiskAssessment;
  nextStatuses: FindingStatus[];
  sources: FindingSource[];
  history: FindingHistory[];
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface LookupItem {
  id: number;
  name: string;
}

export interface Lookups {
  applications: LookupItem[];
  teams: LookupItem[];
  scanners: LookupItem[];
  owasp2021: string[];
  owasp2025: string[];
}

export interface CountByLabel {
  label: string;
  count: number;
}

export interface MttrBySeverity {
  severity: RiskLevel;
  closedCount: number;
  meanDays: number | null;
}

export interface DashboardMetrics {
  totalFindings: number;
  criticalFindings: number;
  openFindings: number;
  falsePositives: number;
  slaBreaches: number;
  meanTimeToRemediateDays: number | null;
  closedLast90Days: number;
  bySeverity: CountByLabel[];
  byPriority: CountByLabel[];
  byStatus: CountByLabel[];
  byOwasp2021: CountByLabel[];
  byOwasp2025: CountByLabel[];
  openAging: CountByLabel[];
  mttrBySeverity: MttrBySeverity[];
  asOf: string;
}

export interface Ticket {
  ticketId: string;
  findingKey: string;
  title: string;
  assignedTeam: string;
  priority: RiskLevel;
  severity: RiskLevel;
  dueDate: string;
  tags: string[];
  markdown: string;
}

export interface ImportSummary {
  tools: string;
  resultsRead: number;
  created: number;
  merged: number;
  reopened: number;
  verifiedClosed: number;
  skipped: string[];
}

export interface RiskPolicy {
  risk: {
    cvssWeight: number;
    internetFacingPoints: number;
    sensitiveDataPoints: number;
    exploitAvailablePoints: number;
    criticalThreshold: number;
    highThreshold: number;
    mediumThreshold: number;
    severityFloorCvss: number;
    floorForKnownExploited: boolean;
    floorLevel: RiskLevel;
  };
  sla: { criticalDays: number; highDays: number; mediumDays: number; lowDays: number };
}

export interface FindingFilter {
  search?: string;
  applicationId?: number;
  scannerId?: number;
  severity?: RiskLevel;
  priority?: RiskLevel;
  status?: FindingStatus;
  openOnly?: boolean;
  owasp?: string;
  sort: FindingSort;
  descending: boolean;
  page: number;
  pageSize: number;
}

export interface ProblemDetails {
  title?: string;
  status?: number;
  detail?: string;
  errors?: Record<string, string[]>;
}
