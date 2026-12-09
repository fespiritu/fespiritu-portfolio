import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'applications' },
  { path: 'applications', title: 'Applications · CaseTrack', loadComponent: () => import('./pages/applications/applications').then((m) => m.ApplicationsPage) },
  { path: 'applications/:id', title: 'Application · CaseTrack', loadComponent: () => import('./pages/application-detail/application-detail').then((m) => m.ApplicationDetailPage) },
  { path: 'reports/case-aging', title: 'Case aging report · CaseTrack', loadComponent: () => import('./pages/case-aging/case-aging').then((m) => m.CaseAgingPage) },
  { path: 'about', title: 'About this demo · CaseTrack', loadComponent: () => import('./pages/about/about').then((m) => m.AboutPage) },
  { path: '**', redirectTo: 'applications' },
];
