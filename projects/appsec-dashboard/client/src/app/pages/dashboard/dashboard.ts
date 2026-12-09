import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiService, problemMessage } from '../../core/api.service';
import { DashboardMetrics, FindingStatus, STATUS_LABEL } from '../../core/models';
import { BarTable } from '../../shared/bar-table';

@Component({
  selector: 'app-dashboard',
  imports: [BarTable, RouterLink, DecimalPipe, DatePipe],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class DashboardPage {
  private readonly api = inject(ApiService);

  protected readonly metrics = signal<DashboardMetrics | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly owaspEdition = signal<'2025' | '2021'>('2025');

  constructor() {
    this.api.dashboard().subscribe({
      next: (m) => this.metrics.set(m),
      error: (e) => this.error.set(problemMessage(e).message),
    });
  }

  protected readonly statusRows = computed(() =>
    (this.metrics()?.byStatus ?? []).map((r) => ({ ...r, label: STATUS_LABEL[r.label as FindingStatus] ?? r.label })),
  );
}
