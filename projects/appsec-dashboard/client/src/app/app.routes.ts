import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', title: 'Dashboard · AppSec Triage', loadComponent: () => import('./pages/dashboard/dashboard').then((m) => m.DashboardPage) },
  { path: 'findings', title: 'Findings · AppSec Triage', loadComponent: () => import('./pages/findings/findings').then((m) => m.FindingsPage) },
  { path: 'findings/:id', title: 'Finding · AppSec Triage', loadComponent: () => import('./pages/finding-detail/finding-detail').then((m) => m.FindingDetailPage) },
  { path: 'import', title: 'Import scan · AppSec Triage', loadComponent: () => import('./pages/import/import').then((m) => m.ImportPage) },
  { path: 'risk-model', title: 'Risk model · AppSec Triage', loadComponent: () => import('./pages/risk-model/risk-model').then((m) => m.RiskModelPage) },
  { path: '**', redirectTo: '' },
];
