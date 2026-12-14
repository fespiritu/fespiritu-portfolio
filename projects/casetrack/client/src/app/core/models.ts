// Mirrors the API's records (src/CaseTrack.Api/Data/Models.cs). JSON is camelCase; dates are
// local date-times without an offset ("2026-12-09T00:00:00").

export interface Office {
  officeCode: string;
  name: string;
  county: string;
}

export interface BenefitProgram {
  programCode: string;
  name: string;
  processingDays: number;
}

export interface Status {
  statusCode: string;
  name: string;
  isFinal: boolean;
}

export interface Lookups {
  offices: Office[];
  programs: BenefitProgram[];
  statuses: Status[];
}

/** The sort allow-list enforced by the API (Infrastructure.cs, Validation.Sorts). */
export type ApplicationSort =
  | 'SubmittedOn'
  | 'CaseNumber'
  | 'Applicant'
  | 'Program'
  | 'Office'
  | 'Status'
  | 'DaysOpen';

export const SORTS: ApplicationSort[] = ['SubmittedOn', 'CaseNumber', 'Applicant', 'Program', 'Office', 'Status', 'DaysOpen'];

export interface ApplicationFilter {
  search?: string;
  office?: string;
  program?: string;
  status?: string;
  submittedFrom?: string;
  submittedTo?: string;
  overdueOnly?: boolean;
  sort: ApplicationSort;
  descending: boolean;
  page: number;
  pageSize: number;
}

export interface ApplicationRow {
  applicationId: number;
  caseNumber: string;
  applicantName: string;
  programCode: string;
  programName: string;
  officeCode: string;
  officeName: string;
  statusCode: string;
  statusName: string;
  submittedOn: string;
  decidedOn: string | null;
  daysOpen: number;
  dueOn: string;
  isOverdue: boolean;
  caseworkerName: string | null;
}

export interface SearchResult {
  items: ApplicationRow[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface HistoryEntry {
  fromStatus: string | null;
  toStatus: string;
  changedAt: string;
  changedBy: string;
  note: string | null;
}

export interface NextStatus {
  statusCode: string;
  name: string;
  requiresNote: boolean;
}

/** One application. SSN, date of birth and email arrive masked by the database. */
export interface ApplicationDetail {
  applicationId: number;
  caseNumber: string;
  firstName: string;
  lastName: string;
  ssn: string;
  dateOfBirth: string;
  email: string | null;
  zipCode: string;
  programCode: string;
  programName: string;
  processingDays: number;
  officeCode: string;
  officeName: string;
  statusCode: string;
  statusName: string;
  isFinal: boolean;
  submittedOn: string;
  decidedOn: string | null;
  dueOn: string;
  householdSize: number;
  monthlyIncome: number;
  caseworkerName: string | null;
  rowVersion: string;
  history: HistoryEntry[];
  nextStatuses: NextStatus[];
}

export interface StatusChange {
  toStatus: string;
  note: string | null;
  rowVersion: string;
}

export interface CaseAgingRow {
  officeCode: string;
  officeName: string;
  programCode: string;
  programName: string;
  processingDays: number;
  received: number;
  openCount: number;
  open_0_15: number;
  open_16_30: number;
  open_31_45: number;
  open_46_60: number;
  open_Over60: number;
  overdueOpen: number;
  decided: number;
  decidedOnTime: number;
  timelinessPct: number | null;
  avgDaysToDecision: number | null;
}

/** The report rows plus the date range they actually cover (the demo may answer a different one). */
export interface CaseAgingReport {
  rows: CaseAgingRow[];
  office: string;
  from: string;
  to: string;
}

export interface ProblemDetails {
  title?: string;
  status?: number;
  detail?: string;
  errors?: Record<string, string[]>;
}

/** Local calendar date as yyyy-MM-dd (what the API's DateOnly parameters expect). */
export function isoDate(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}
