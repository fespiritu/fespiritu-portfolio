import { DecimalPipe, PercentPipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { ApiService, problemMessage } from '../../core/api.service';
import { RiskPolicy } from '../../core/models';

@Component({
  selector: 'app-risk-model',
  imports: [DecimalPipe, PercentPipe],
  templateUrl: './risk-model.html',
  styles: `
    .lede { color: var(--c-muted); max-width: 75ch; }
    .formula { font-size: 1.1rem; background: var(--c-surface); border-left: 6px solid var(--c-primary); padding: 0.75rem 1rem; overflow-x: auto; }
    section { max-width: 60rem; }
    .flow { list-style: none; padding: 0; display: flex; flex-direction: column; gap: 0.35rem; }
    .flow li { background: var(--c-surface); border: 1px solid var(--c-line); border-radius: var(--radius); padding: 0.5rem 0.75rem; }
  `,
})
export class RiskModelPage {
  protected readonly policy = signal<RiskPolicy | null>(null);
  protected readonly error = signal<string | null>(null);

  constructor() {
    inject(ApiService).riskPolicy().subscribe({
      next: (p) => this.policy.set(p),
      error: (e) => this.error.set(problemMessage(e).message),
    });
  }
}
