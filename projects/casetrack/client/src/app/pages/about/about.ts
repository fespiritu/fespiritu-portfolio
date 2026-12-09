import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { RuntimeConfig } from '../../core/runtime-config';

@Component({
  selector: 'app-about',
  imports: [RouterLink],
  templateUrl: './about.html',
  styles: `
    .prose { max-width: 75ch; }
    dl.stack div { margin-bottom: 0.9rem; }
    dl.stack dt { font-weight: 700; }
    dl.stack dd { margin: 0.15rem 0 0; }
  `,
})
export class AboutPage {
  protected readonly demo = inject(RuntimeConfig).demo;
}
