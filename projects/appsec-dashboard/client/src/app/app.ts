import { Component, ElementRef, inject, viewChild } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { ApiService } from './core/api.service';
import { RuntimeConfig } from './core/runtime-config';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  protected readonly api = inject(ApiService);
  protected readonly config = inject(RuntimeConfig);
  private readonly main = viewChild.required<ElementRef<HTMLElement>>('main');
  private firstNavigation = true;

  constructor() {
    // After each in-app navigation, move focus to the new page's heading so screen reader and
    // keyboard users start at the top of the new content (WCAG 2.4.3). Not on first load.
    inject(Router).events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe(() => {
      if (this.firstNavigation) {
        this.firstNavigation = false;
        return;
      }
      setTimeout(() => {
        const heading = this.main().nativeElement.querySelector<HTMLElement>('h1');
        if (heading) {
          heading.setAttribute('tabindex', '-1');
          heading.focus();
        }
      });
    });
  }

  protected skipToMain(event: Event): void {
    event.preventDefault();
    const el = this.main().nativeElement;
    el.focus();
    el.scrollIntoView();
  }

  protected changeAnalyst(event: Event): void {
    this.api.setAnalyst((event.target as HTMLInputElement).value);
  }
}
