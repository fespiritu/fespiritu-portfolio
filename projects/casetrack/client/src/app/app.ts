import { Component, ElementRef, inject, viewChild } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { RuntimeConfig } from './core/runtime-config';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  protected readonly config = inject(RuntimeConfig);
  private readonly main = viewChild.required<ElementRef<HTMLElement>>('main');
  private firstNavigation = true;
  private lastPath = '';

  constructor() {
    // After each in-app navigation to another page, move focus to the new page's heading so screen
    // reader and keyboard users start at the top of the new content (WCAG 2.4.3). Not on first load,
    // and not when only the query string changes (filter, sort, page), where focus stays put.
    inject(Router).events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe((e) => {
      const path = e.urlAfterRedirects.split('?')[0];
      const samePage = path === this.lastPath;
      this.lastPath = path;
      if (this.firstNavigation || samePage) {
        this.firstNavigation = false;
        return;
      }
      this.focusHeading();
    });
  }

  private focusHeading(attempt = 0): void {
    setTimeout(() => {
      const heading = this.main().nativeElement.querySelector<HTMLElement>('h1');
      if (heading) {
        heading.setAttribute('tabindex', '-1');
        heading.focus();
      } else if (attempt < 20) {
        this.focusHeading(attempt + 1); // the page is still loading its data
      }
    }, attempt ? 50 : 0);
  }

  protected skipToMain(event: Event): void {
    event.preventDefault();
    const el = this.main().nativeElement;
    el.focus();
    el.scrollIntoView();
  }
}
