import { Component, computed, input } from '@angular/core';
import { CountByLabel } from '../core/models';

/**
 * An accessible bar chart: a real data table whose last column draws the bar.
 * Screen readers read label and count as table cells; the bar is decoration (aria-hidden).
 * The count is printed next to every bar, so nothing depends on reading bar length or color.
 */
@Component({
  selector: 'app-bar-table',
  template: `
    <table class="data bars">
      <caption>{{ caption() }}</caption>
      <thead>
        <tr>
          <th scope="col">{{ labelHeader() }}</th>
          <th scope="col" class="num">{{ countHeader() }}</th>
          <th scope="col"><span class="visually-hidden">Bar</span></th>
        </tr>
      </thead>
      <tbody>
        @for (row of rows(); track row.label) {
          <tr>
            <th scope="row">
              @if (levelBadges()) {
                <span class="badge level-{{ row.label }}">{{ row.label }}</span>
              } @else {
                {{ row.label }}
              }
            </th>
            <td class="num">{{ row.count }}</td>
            <td class="bar-cell" aria-hidden="true">
              <span class="bar" [class]="levelBadges() ? 'bar level-' + row.label : 'bar'" [style.width.%]="percent(row.count)"></span>
            </td>
          </tr>
        } @empty {
          <tr><td colspan="3">No data yet.</td></tr>
        }
      </tbody>
    </table>
  `,
  styles: `
    .bars .bar-cell { width: 55%; }
    .bar { display: block; height: 1.1rem; min-width: 2px; border-radius: 3px; background: var(--c-primary); }
    .bar.level-Medium { background: #b88a00; }
    .bar.level-Low { background: #4f7fb3; }
    th[scope='row'] { font-weight: 600; }
  `,
})
export class BarTable {
  readonly caption = input.required<string>();
  readonly rows = input.required<CountByLabel[]>();
  readonly labelHeader = input('Category');
  readonly countHeader = input('Findings');
  readonly levelBadges = input(false);

  private readonly max = computed(() => Math.max(1, ...this.rows().map((r) => r.count)));

  percent(count: number): number {
    return (count / this.max()) * 100;
  }
}
