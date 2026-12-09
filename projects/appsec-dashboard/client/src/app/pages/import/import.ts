import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiService, problemMessage } from '../../core/api.service';
import { ImportSummary, Lookups } from '../../core/models';

/** Real scan results committed in the repo (scans/results), copied into the app's public folder. */
export const BUNDLED_SCANS = [
  { file: 'semgrep.sarif', label: 'Semgrep (SAST) scan of the training code' },
  { file: 'gitleaks.sarif', label: 'gitleaks (secrets) scan of the repository' },
  { file: 'dotnet-packages.sarif', label: '.NET vulnerable package scan (SCA)' },
  { file: 'npm-audit.sarif', label: 'npm audit (SCA)' },
];

@Component({
  selector: 'app-import',
  imports: [RouterLink],
  templateUrl: './import.html',
  styleUrl: './import.scss',
})
export class ImportPage {
  private readonly api = inject(ApiService);
  protected readonly bundled = BUNDLED_SCANS;
  protected readonly lookups = signal<Lookups | null>(null);
  protected readonly summary = signal<ImportSummary | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly fileError = signal<string | null>(null);
  protected readonly busy = signal(false);

  constructor() {
    this.api.lookups().subscribe({ next: (l) => this.lookups.set(l) });
  }

  /** Bundled scans were run against this repository, so point the import at its application. */
  protected bundledChanged(event: Event, appSelect: HTMLSelectElement): void {
    if (!(event.target as HTMLSelectElement).value) return;
    const repo = this.lookups()?.applications.find((a) => a.name === 'Portfolio Repository');
    if (repo) appSelect.value = String(repo.id);
  }

  protected async submit(event: Event): Promise<void> {
    event.preventDefault();
    this.error.set(null);
    this.fileError.set(null);
    this.summary.set(null);

    const form = new FormData(event.target as HTMLFormElement);
    const applicationId = Number(form.get('applicationId'));
    const bundled = form.get('bundled') as string | null;
    let file = form.get('file') as File | null;

    if (bundled) {
      const response = await fetch(`scans/${bundled}`);
      if (!response.ok) {
        this.error.set(`Could not load the bundled scan ${bundled}.`);
        return;
      }
      file = new File([await response.blob()], bundled, { type: 'application/json' });
    }

    if (!file || file.size === 0) {
      this.fileError.set('Choose a SARIF file, or pick one of the bundled real scans.');
      (event.target as HTMLFormElement).querySelector<HTMLElement>('#sarif-file')?.focus();
      return;
    }

    this.busy.set(true);
    this.api.importSarif(applicationId, file).subscribe({
      next: (s) => {
        this.summary.set(s);
        this.busy.set(false);
      },
      error: (e) => {
        this.error.set(problemMessage(e).message);
        this.busy.set(false);
      },
    });
  }
}
